// setup.mjs commands that take secrets, with stand-ins (test/fake-cli of the bridge, a recorded child starter, a fake
// terminal) in a temporary AI_BRIDGE_HOME; DPAPI is the real one on fake values. The two gates (no terminal; an agent
// marker) stop login / key before anything starts; setup-token gets the bridge's claude environment without a token
// and with updates off; the pasted token is stored, the window and its scroll-back cleared, auth status run; no value
// is ever printed. Also: hidden input on a fake raw terminal, forget, the real entry run without a terminal, setup.cmd
// from another folder, start-bridge.cmd, the Node check, and every setup.cmd command INSTALL.md names exists.
// Run: node test/setup.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { PassThrough } from 'node:stream';
import { execFileSync, spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url)), SETUP = path.join(HERE, '..');
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'setup-test-'));
// the temporary folder goes even when the run stops early (a failed check that throws, Ctrl+C)
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
process.once('SIGINT', () => process.exit(130));
delete process.env.AI_BRIDGE_CONFIG;   // a developer shell's real config is never written by these tests
process.env.AI_BRIDGE_HOME = T;
const { makeCtx, readHidden, waitLine, GATE_LINE, AGENT_MARKERS } = await import('../setup/common.mjs');
const { CLOSE_LINE } = await import('../setup/secrets-cmd.mjs');
const { main, COMMANDS, nodeProblem } = await import('../setup.mjs');
const { readSecrets } = await import('../../ai-bridge/llm/secrets.mjs');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

const FAKE = path.join(SETUP, '..', 'ai-bridge', 'test', 'fake-cli');
const bins = { claude: [process.execPath, path.join(FAKE, 'claude.mjs')], codex: [process.execPath, path.join(FAKE, 'codex.mjs')] };
const TOKEN = 'sk-ant-oat01-FAKEsetup_test_token_0123456789abcdefXYZ';
const KEY = 'sk-proj-FAKEsetup_test_key_000000000000000000';
const tty = () => Object.assign(new PassThrough(), { isTTY: true, isRaw: false, setRawMode(v) { this.isRaw = v; } });
// a context with a fake terminal; spawned children are recorded (cls, setup-token, codex login), hidden input answered
function ctxOf({ isTTY = true, env = {}, answers = [], pre = '', home = T } = {}) {
  const lines = [], spawned = [], stdout = Object.assign(new PassThrough(), { isTTY }), written = [];
  stdout.on('data', (d) => written.push(String(d)));
  const stdin = Object.assign(new PassThrough(), { isTTY });
  const ctx = makeCtx({ env: { ...env, AI_BRIDGE_HOME: home }, home, stdin, stdout, bins, out: (l) => lines.push(l),
    spawnInherit: async (bin, args, o) => { spawned.push({ bin, args, env: o?.env }); return 0; },
    waitLine: async () => pre, readHidden: async () => answers.shift() ?? null });
  return { ctx, lines, spawned, written };
}

// ---------------------------------------------------------------- port and status
{
  const home = path.join(T, 'port'), file = path.join(home, 'config.json');
  const c = ctxOf({ home });
  const run = (...args) => main(args, c.ctx);
  const cfg = () => JSON.parse(fs.readFileSync(file, 'utf8'));
  ok(await run('port') === 0 && c.lines.at(-1) === '브리지 포트: 8331 (기본)' && !fs.existsSync(file), 'default port without writing');
  await run('status');
  ok(c.lines.includes('포트: 8331 (기본)'), 'status shows the default port');
  await run('set', 'claude', 'claude-cli');
  ok(await run('port', '9000') === 0 && cfg().port === 9000 && cfg().characters.claude.way === 'claude-cli', 'port preserves the table');
  ok(await run('port') === 0 && c.lines.at(-1) === '브리지 포트: 9000 (config.json)', 'port shows the configured value');
  await run('status');
  ok(c.lines.includes('포트: 9000 (http://127.0.0.1:9000)'), 'status shows the configured URL');
  for (const bad of ['0', '65536', '5.1', '1e3', 'x']) {
    ok(await run('port', bad) === 1 && cfg().port === 9000, `port rejects ${bad} without changing config`);
  }
  for (const [n, reset] of [[1, 'reset'], [65535, 'default']]) {
    ok(await run('port', String(n)) === 0 && cfg().port === n && await run('port', reset) === 0 &&
      !('port' in cfg()) && cfg().characters.claude.way === 'claude-cli', `port ${n} and ${reset}`);
  }
}

// ---------------------------------------------------------------- kg-build
{
  const { parseLibraryFoldersVdf, findCoreKeeperDir, defaultAiPlayersDir } = await import('../setup/kg-build.mjs');
  const lib = 'D:\\Steam Games', steam = path.join(T, 'Steam');
  const vdf = '"libraryfolders" { "0" { "path" "C:\\\\Steam" } "1" { "path" "D:\\\\Steam Games" } }';
  ok(parseLibraryFoldersVdf(vdf).join('|') === 'C:\\Steam|' + lib, 'VDF paths with spaces and escaped separators');
  const game = path.join(lib, 'steamapps', 'common', 'Core Keeper');
  const id = 'CoreKeeper_Data/StreamingAssets/Conf/ID/ObjectID.json';
  const manifest = (d) => path.join(d, '..', '..', 'appmanifest_1621690.acf');
  const hasDir = (dirs) => (f) => dirs.some((d) => f === path.join(d, id) || f === manifest(d));
  const search = { env: {}, steamRoots: [steam], fsImpl: {
    existsSync: hasDir([game, 'first', 'second']),
    readFileSync: (f) => f === path.join(steam, 'steamapps/libraryfolders.vdf') ? vdf : '',
  } };
  ok(findCoreKeeperDir(search) === game && findCoreKeeperDir({ ...search, steamRoots: [] }) === null, 'game found via Steam library only');
  ok(findCoreKeeperDir({ env: {}, steamRoots: [], gameArg: 'no-acf', fsImpl: { existsSync: (f) => f === path.join('no-acf', id) } }) === null,
    'game dir without appmanifest_1621690.acf is rejected');
  search.env.CORE_KEEPER_DIR = 'second';
  ok(findCoreKeeperDir(search) === 'second' && findCoreKeeperDir({ ...search, gameArg: 'first' }) === 'first', 'game override precedes environment and Steam');
  ok(findCoreKeeperDir({ ...search, gameArg: 'bad-explicit' }) === null, 'invalid explicit --game never silently falls back');
  const localRoot = path.join(T, 'local-steam', 'steamapps');
  const local = path.join(localRoot, 'common', 'Core Keeper'), home = path.join(T, 'bridge'), data = path.join(home, 'knowledge');
  fs.mkdirSync(path.dirname(path.join(local, id)), { recursive: true });
  fs.writeFileSync(path.join(local, id), '{}');
  fs.writeFileSync(path.join(localRoot, 'appmanifest_1621690.acf'), '"AppState" { "buildid" "1" "LastUpdated" "1" }');
  const c = ctxOf({ home, env: { USERPROFILE: T, CORE_KEEPER_DIR: local } });
  const players = defaultAiPlayersDir(c.ctx.env), dump = path.join(players, 'knowledge-dump.json');
  ok(players === path.join(T, 'AppData/LocalLow/Pugstorm/Core Keeper/AIPlayers'), 'AIPlayers in the user profile');
  ok(await main(['kg-build', '--game='], c.ctx) === 1 && !c.spawned.length, 'empty --game is rejected');
  ok(await main(['kg-build'], c.ctx) === 1 && c.lines.at(-1).includes('/ai kgdump') && !c.spawned.length, 'missing dump gives chat instructions');
  fs.mkdirSync(players, { recursive: true });
  fs.writeFileSync(dump, '{}');
  const tool = (name) => path.join(SETUP, '..', 'knowledge', name);
  ok(await main(['kg-build'], c.ctx) === 0 && c.spawned.every(s => s.bin === process.execPath) &&
    JSON.stringify(c.spawned.map(s => s.args)) === JSON.stringify([
      [tool('build.mjs'), '--game', local, '--dump', dump, '--data', data],
      [tool('memcatalog.mjs'), '--data', data, '--out', path.join(players, 'memsql-catalog')],
    ]), 'kg-build starts build then catalog in user folders');
  const custom = path.join(T, 'custom.json');
  fs.writeFileSync(custom, '{}');
  ok(await main(['kg-build', '--game', local, '--dump', custom, '--no-catalog'], c.ctx) === 0 &&
    c.spawned.length === 3 && c.spawned[2].args.includes(custom), 'kg-build explicit paths and --no-catalog');
  let calls = 0;
  c.ctx.runNode = async () => { calls++; return 2; };
  ok(await main(['kg-build'], c.ctx) === 1 && calls === 1, 'failed build stops before catalog');
  let catCalls = 0;
  c.ctx.runNode = async () => { catCalls++; return catCalls === 1 ? 0 : 2; };
  ok(await main(['kg-build'], c.ctx) === 1 && catCalls === 2 && c.lines.at(-1).includes('카탈로그 생성에 실패'), 'failed memcatalog returns 1 after build');

  // When resources.assets exists, kg-build also runs names-extra.mjs into build-scoped folder (or root fallback) and clears stale file on error/skip
  fs.writeFileSync(path.join(local, 'CoreKeeper_Data', 'resources.assets'), '');
  const cRes = ctxOf({ home, env: { USERPROFILE: T, CORE_KEEPER_DIR: local } });
  ok(await main(['kg-build'], cRes.ctx) === 0 &&
    JSON.stringify(cRes.spawned.map(s => s.args)) === JSON.stringify([
      [tool('build.mjs'), '--game', local, '--dump', dump, '--data', data],
      [tool('names-extra.mjs'), '--data', data, '--game', local, '--out', path.join(data, 'names-extra.json')],
      [tool('memcatalog.mjs'), '--data', data, '--out', path.join(players, 'memsql-catalog')],
    ]), 'kg-build extracts names-extra.json when resources.assets exists');
  fs.mkdirSync(path.join(data, '27122090'), { recursive: true });
  fs.writeFileSync(path.join(data, 'current.txt'), '27122090\n');
  const buildScopedOut = path.join(data, '27122090', 'names-extra.json');
  const rootStaleOut = path.join(data, 'names-extra.json');
  const cBuild = ctxOf({ home, env: { USERPROFILE: T, CORE_KEEPER_DIR: local } });
  ok(await main(['kg-build'], cBuild.ctx) === 0 &&
    JSON.stringify(cBuild.spawned[1].args) === JSON.stringify([tool('names-extra.mjs'), '--data', data, '--game', local, '--out', buildScopedOut]),
    'kg-build targets data/<build>/names-extra.json when current.txt exists');
  fs.writeFileSync(buildScopedOut, '{}');
  fs.writeFileSync(rootStaleOut, '{}');
  const stepSeq = [];
  cRes.ctx.runNode = async (script) => { stepSeq.push(path.basename(script)); return script.endsWith('names-extra.mjs') ? 1 : 0; };
  ok(await main(['kg-build'], cRes.ctx) === 0 && stepSeq.join(',') === 'build.mjs,names-extra.mjs,memcatalog.mjs'
    && cRes.lines.some(l => l.includes('추가 이름 추출을 건너뛰고'))
    && !fs.existsSync(buildScopedOut) && !fs.existsSync(rootStaleOut),
    'names-extra failure is non-fatal, clears stale files, and continues to memcatalog');
  fs.rmSync(path.join(local, 'CoreKeeper_Data', 'resources.assets'), { force: true });
  fs.writeFileSync(buildScopedOut, '{}');
  fs.writeFileSync(rootStaleOut, '{}');
  const cNoRes = ctxOf({ home, env: { USERPROFILE: T, CORE_KEEPER_DIR: local } });
  ok(await main(['kg-build'], cNoRes.ctx) === 0 && !fs.existsSync(buildScopedOut) && !fs.existsSync(rootStaleOut),
    'missing resources.assets clears stale names-extra.json files');

  // loadGraph prefers dataRoot/<build>/names-extra.json > dataRoot/names-extra.json > package fallback, and survives corrupt JSON
  const { loadGraph } = await import('../../knowledge/kg.mjs');
  const kgDir = path.join(T, 'kg-local-extra');
  fs.mkdirSync(path.join(kgDir, '999'), { recursive: true });
  fs.writeFileSync(path.join(kgDir, 'current.txt'), '999\n');
  fs.writeFileSync(path.join(kgDir, '999', 'graph.json'), JSON.stringify({
    version: 1, game: { steamBuildId: 999 }, nodes: { 'o:3020': { id: 3020, name: 'SlimeBoss', ko: '' } }, edges: [],
  }));
  fs.writeFileSync(path.join(kgDir, 'names-extra.json'), JSON.stringify({
    build: 999, names: [{ k: 'o:3020', name: 'SlimeBoss', ko: '루트 글러치', en: 'Root Glurch', term: 'Names/SlimeBoss' }],
  }));
  ok(loadGraph(kgDir).nodes['o:3020'].ko === '루트 글러치', 'loadGraph applies names-extra.json from dataRoot');
  fs.writeFileSync(path.join(kgDir, '999', 'names-extra.json'), JSON.stringify({
    build: 999, names: [{ k: 'o:3020', name: 'SlimeBoss', ko: '빌드 글러치', en: 'Build Glurch', term: 'Names/SlimeBoss' }],
  }));
  ok(loadGraph(kgDir).nodes['o:3020'].ko === '빌드 글러치', 'loadGraph prefers dataRoot/<build>/names-extra.json over dataRoot/names-extra.json');
  fs.writeFileSync(path.join(kgDir, '999', 'names-extra.json'), '{corrupt json');
  const loadedCorrupt = loadGraph(kgDir);
  ok(loadedCorrupt.nodes['o:3020'].name === 'SlimeBoss' && loadedCorrupt.nodes['o:3020'].ko === '',
    'loadGraph survives corrupt names-extra.json without disabling the graph');
  fs.writeFileSync(path.join(kgDir, '999', 'names-extra.json'), JSON.stringify({ build: 999, names: {} }));
  const loadedBadType = loadGraph(kgDir);
  ok(loadedBadType.nodes['o:3020'].name === 'SlimeBoss' && loadedBadType.nodes['o:3020'].ko === '',
    'loadGraph survives non-array names field in names-extra.json');
  fs.writeFileSync(path.join(kgDir, '999', 'names-extra.json'), JSON.stringify({
    build: 999, names: [null, 'bad', { k: 'o:3020', name: 'SlimeBoss', ko: '유효 글러치', term: 'Names/SlimeBoss' }],
  }));
  ok(loadGraph(kgDir).nodes['o:3020'].ko === '유효 글러치',
    'loadGraph skips malformed entries in names-extra.json and applies valid ones');
  fs.rmSync(path.join(kgDir, '999', 'names-extra.json'), { force: true });
  fs.rmSync(path.join(kgDir, 'names-extra.json'), { force: true });
  const loadedFallback = loadGraph(kgDir);
  ok(loadedFallback.nodes['o:3020'].name === 'SlimeBoss', 'loadGraph falls back cleanly when local names-extra.json is absent');

  // Rebuilding an identical graph with a newer timestamp preserves existing catalog file bytes and SHA-256
  const { writePackage } = await import('../../knowledge/memcatalog.mjs');
  const catOut = path.join(T, 'cat-idempotent');
  const baseGraph = { version: 1, game: { steamBuildId: 26332184, appVersion: '1.0' }, built: '2026-12-15T00:00:00.000Z', nodes: { 'o:1': { id: 1, name: 'Wood' } }, edges: [] };
  const firstPkg = writePackage(baseGraph, catOut);
  const secondPkg = writePackage({ ...baseGraph, built: '2026-12-15T01:23:45.000Z' }, catOut);
  ok(firstPkg.id === secondPkg.id && firstPkg.fileSha === secondPkg.fileSha
    && fs.readFileSync(firstPkg.file, 'utf8') === firstPkg.text
    && fs.readFileSync(path.join(catOut, 'current.txt'), 'utf8').trim() === `${firstPkg.id} ${firstPkg.fileSha}`,
    'memcatalog writePackage preserves existing fileSha on identical graph with newer built timestamp');
}

// ---------------------------------------------------------------- gates
for (const [what, o] of [['stdin/stdout not a terminal', { isTTY: false }], ['a terminal but CLAUDECODE=1', { env: { CLAUDECODE: '1' } }], ['a terminal but CODEX_SANDBOX set', { env: { CODEX_SANDBOX: 'seatbelt' } }], ['a terminal but CODEX_CI set', { env: { CODEX_CI: '1' } }], ['a terminal but ANTIGRAVITY_AGENT set', { env: { ANTIGRAVITY_AGENT: '1' } }], ['a terminal but TERM=dumb', { env: { TERM: 'dumb' } }]]) {
  for (const cmd of [['login', 'claude'], ['login', 'codex'], ['key', 'openai']]) {
    const c = ctxOf({ ...o, answers: [TOKEN] });
    const code = await main(cmd, c.ctx);
    ok(code === 2 && c.lines.join('|') === GATE_LINE && c.spawned.length === 0, `${what}: ${cmd.join(' ')} prints one line, exit 2, starts nothing`, `${code} ${c.lines.join('|')} ${c.spawned.length}`);
  }
}

// ---------------------------------------------------------------- login claude
{
  const c = ctxOf({ env: { PATH: process.env.PATH, SystemRoot: process.env.SystemRoot, ANTHROPIC_API_KEY: 'x', CLAUDE_CODE_OAUTH_TOKEN: 'from-parent' }, answers: ['not a token', TOKEN] });
  const code = await main(['login', 'claude'], c.ctx);
  const st = c.spawned.find((s) => s.args.includes('setup-token'));
  ok(code === 0 && st && JSON.stringify(st.bin) === JSON.stringify(bins.claude), 'login claude: setup-token started with the pinned binary', c.lines.join(' | '));
  ok(st?.env.DISABLE_UPDATES === '1' && st.env.CLAUDE_CONFIG_DIR === path.join(T, 'claude-config') && !('CLAUDE_CODE_OAUTH_TOKEN' in st.env) && !('ANTHROPIC_API_KEY' in st.env), 'setup-token env: updates off, own config folder, no token, no parent key', JSON.stringify(st?.env));
  ok(c.lines.some((l) => /토큰 꼴이 아닙니다/.test(l)), 'a pasted text that is not a token: asked again');
  ok(c.written.join('').includes('\x1b[H\x1b[2J\x1b[3J'), 'the window cleared with ESC[H ESC[2J ESC[3J');
  const cls = c.spawned.find((s) => s.args.join(' ') === '/d /c cls');
  ok(cls && /cmd\.exe$/i.test(String(cls.bin)) && c.spawned.indexOf(cls) > c.spawned.indexOf(st), 'then cmd /c cls on the same console', JSON.stringify(cls));
  ok(c.lines.at(-1) === 'claude 로그인 확인됨. 토큰이 이 창 위쪽에 남아 있지 않은지 확인하고 창을 닫아 주세요.', 'auth status ok: the closing line', c.lines.at(-1));
  const s = await readSecrets(T);
  ok(s.claude_token?.value === TOKEN && /^\d{4}-\d{2}-\d{2}$/.test(s.claude_token.saved), 'the token stored (DPAPI) with the day');
  ok(!c.lines.join('\n').includes(TOKEN) && !c.written.join('').includes(TOKEN), 'the token is never printed by setup');
}

// ---------------------------------------------------------------- login claude ending early after setup-token: the window is still cleared
{
  const cleared = (c) => c.written.join('').includes('\x1b[H\x1b[2J\x1b[3J') && c.spawned.some((x) => x.args.join(' ') === '/d /c cls');
  const a = ctxOf({ answers: [null] });
  ok(await main(['login', 'claude'], a.ctx) === 1 && cleared(a) && a.lines.slice(-2).join('|') === `그만둠.|${CLOSE_LINE}`, 'Ctrl+C at the paste: cleared, "그만둠.", the closing line', a.lines.join(' | '));
  const a0 = ctxOf({ pre: null });
  ok(await main(['login', 'claude'], a0.ctx) === 1 && cleared(a0) && a0.lines.slice(-2).join('|') === `그만둠.|${CLOSE_LINE}`, 'Ctrl+C at the copy pause: cleared, "그만둠.", the closing line', a0.lines.join(' | '));
  const alternate = 'ant-new-format-token-0123456789abcdef';
  const authFile = path.join(T, 'fake-auth.json');
  fs.writeFileSync(authFile, JSON.stringify({ loggedIn: false }));
  try {
    const failed = ctxOf({ answers: [alternate] });
    ok(await main(['login', 'claude'], failed.ctx) === 1 && cleared(failed) && failed.lines.at(-1).includes('기존 토큰 유지') &&
      (await readSecrets(T)).claude_token?.value === TOKEN, 'failed login with an unfamiliar token preserves the existing token');
  } finally { fs.unlinkSync(authFile); }
  const spaced = ctxOf({ answers: ['ant-new-format-token-\u00A00123456789abcdef', null] });
  ok(await main(['login', 'claude'], spaced.ctx) === 1 && spaced.lines.some(l => l.includes('토큰 꼴이 아닙니다')) &&
    (await readSecrets(T)).claude_token?.value === TOKEN, 'reject an unfamiliar token containing a non-breaking space');
  const next = ctxOf({ answers: ['not a token even when long enough', `  ${alternate}\r\n`] });
  ok(await main(['login', 'claude'], next.ctx) === 0 && cleared(next) && (await readSecrets(T)).claude_token?.value === alternate,
    'new token format: reject embedded spaces, allow surrounding whitespace/line-wrap, then store the hidden token');
  ok(next.lines.some(l => l.includes('예상 토큰 앞머리')) && next.lines.at(-1).includes('로그인 확인됨') &&
    !next.lines.join('').includes(alternate) && !next.written.join('').includes(alternate), 'warn and verify login without printing the token');
  const direct = ctxOf({ pre: TOKEN, answers: [] });
  ok(await main(['login', 'claude'], direct.ctx) === 0 && cleared(direct) && (await readSecrets(T)).claude_token?.value === TOKEN, 'token pasted right at the copy pause: accepted, stored, and cleared', direct.lines.join(' | '));
  const w = ctxOf({ answers: ['x', 'y', 'z'] });
  ok(await main(['login', 'claude'], w.ctx) === 1 && cleared(w) && w.lines.slice(-2).join('|') === `토큰 꼴이 세 번 맞지 않아 그만둠.|${CLOSE_LINE}`, 'three wrong pastes: cleared, said so, the closing line', w.lines.join(' | '));
  const H = path.join(T, 'broken-home'); fs.mkdirSync(H, { recursive: true }); fs.writeFileSync(path.join(H, 'secrets.dat'), Buffer.from('not ours').toString('base64'));
  const b = ctxOf({ answers: [TOKEN], home: H });
  let threw = null; let code; try { code = await main(['login', 'claude'], b.ctx); } catch (e) { threw = e; }
  ok(!threw && code === 1 && cleared(b) && /^비밀값 저장소를 열지 못함: .*secrets\.dat을 지우고 다시 넣으세요\.$/.test(b.lines.at(-2)) && b.lines.at(-1) === CLOSE_LINE, 'a store that cannot be written: one line (no stack), cleared, the closing line', `${threw} ${b.lines.join(' | ')}`);
  ok(!b.lines.join('\n').includes(TOKEN), 'and the token is not in that line');
  const k = ctxOf({ answers: [KEY], home: H });
  ok(await main(['key', 'openai'], k.ctx) === 1 && /비밀값 저장소를 열지 못함/.test(k.lines.at(-1)) && await main(['forget', 'claude'], ctxOf({ home: H }).ctx) === 1, 'key / forget on that store: one line, exit 1');
}

// ---------------------------------------------------------------- login codex, key, forget
{
  const c = ctxOf({ env: { CODEX_HOME: 'C:/elsewhere' } });
  const code = await main(['login', 'codex', '--device-auth'], c.ctx);
  ok(code === 0 && c.spawned[0].args.join(' ') === 'login --device-auth' && c.spawned[0].env.CODEX_HOME === path.join(T, 'codex-home') && c.lines.at(-1) === 'codex 로그인 확인됨(ChatGPT).', 'login codex: codex login in the bridge CODEX_HOME, then login status', c.lines.join(' | '));
  const k = ctxOf({ answers: ['short', KEY] });
  ok(await main(['key', 'openai'], k.ctx) === 0 && (await readSecrets(T)).openai_key?.value === KEY && !k.lines.join('\n').includes(KEY), 'key openai: asked again on a short value, stored, not printed', k.lines.join(' | '));
  const f = ctxOf({ isTTY: false });
  ok(await main(['forget', 'openai'], f.ctx) === 0 && f.lines[0] === 'openai 지움.' && !(await readSecrets(T)).openai_key, 'forget openai (no terminal needed): taken out');
  ok(await main(['forget', 'openai'], f.ctx) === 0 && f.lines[1] === 'openai: 저장된 것 없음.', 'forget again: nothing there');
  ok(await main(['key', 'gemini'], ctxOf().ctx) === 1 && await main(['login', 'grok'], ctxOf().ctx) === 1, 'unknown key / login names: usage, exit 1');
}

// ---------------------------------------------------------------- hidden input on a fake raw terminal
{
  const stdin = tty(), out = [];
  const stdout = { write: (s) => out.push(s) };
  const p = readHidden({ stdin, stdout }, 'P: ');
  stdin.write('sk-ant-x\x1b[200~yz\x1b[201~\b\x7fQ\r');
  const v = await p;
  ok(v === 'sk-ant-xQ' && out.join('') === 'P: **********\b \b\b \b*\n' && !out.join('').includes('sk-ant') && stdin.isRaw === false, 'readHidden: masked with *, backspace (\\b/\\x7f) erases one, paste brackets dropped, raw mode restored', JSON.stringify({ v, out }));
  const se = tty(), outE = [];
  const pe = readHidden({ stdin: se, stdout: { write: (s) => outE.push(s) } }, 'E: ');
  se.write('\b\x7f😀\x7f\x7fab\r');
  ok(await pe === 'ab' && outE.join('') === 'E: *\b \b**\n', 'readHidden: backspace on empty input or surrogate pair erases by code point without touching prompt', JSON.stringify(outE));
  const s2 = tty(); const p2 = readHidden({ stdin: s2, stdout }, ''); s2.write('ab\u0003');
  ok(await p2 === null, 'readHidden: Ctrl+C gives null');
  // a paste broken over lines: in one chunk, and in two chunks a moment apart — the whole value, nothing left over
  const s3 = tty(); const p3 = readHidden({ stdin: s3, stdout }, ''); s3.write('sk-proj-AAAAAAAAAA\r\nBBBBBBBBBB\r');
  ok(await p3 === 'sk-proj-AAAAAAAAAABBBBBBBBBB', 'readHidden: "A\\r\\nB\\r" in one chunk → A and B joined');
  const s4 = tty(); const p4 = readHidden({ stdin: s4, stdout }, ''); s4.write('sk-ant-oat01-AAAAAAAAAA\r'); setTimeout(() => s4.write('BBBBBBBBBB\r'), 60);
  ok(await p4 === 'sk-ant-oat01-AAAAAAAAAABBBBBBBBBB' && s4.read() === null, 'readHidden: "A\\r" then "B\\r" 60 ms later → joined, nothing left in the input');
  const s5 = tty(); const p5 = readHidden({ stdin: s5, stdout }, ''); s5.write('abc\r'); const t5 = Date.now();
  ok(await p5 === 'abc' && Date.now() - t5 < 1000, 'readHidden: one line ends a moment after Enter');
  const q = ctxOf({ answers: [`"${KEY}"`] });
  ok(await main(['key', 'anthropic'], q.ctx) === 0 && (await readSecrets(T)).anthropic_key?.value === KEY, 'key pasted in quotes: stored without them');
  const sp = ctxOf({ answers: [`${KEY.slice(0, 20)}\n${KEY.slice(20)}`] });
  ok(await main(['key', 'anthropic'], sp.ctx) === 0 && (await readSecrets(T)).anthropic_key?.value === KEY, 'key pasted over two lines: stored whole');
  const k3 = ctxOf({ answers: ['a', 'b', 'c'] });
  ok(await main(['key', 'openai'], k3.ctx) === 1 && k3.lines.at(-1) === '키 꼴이 세 번 맞지 않아 그만둠.', 'key wrong three times: ends saying so');
  // waitLine turns raw mode off so mouse selection works on Windows, then returns the line before Enter
  const sw = tty(); sw.setRawMode(true);
  const pw = waitLine({ stdin: sw, stdout }, 'W: ');
  const rawAfter = sw.isRaw;
  sw.write('\r\n');
  ok(rawAfter === false && await pw === '', 'waitLine: turns raw mode off for copying, resolves empty on Enter');
}

// ---------------------------------------------------------------- the real entry, the .cmd files, Node check, INSTALL.md
{
  // the real entry with no agent marker at all, so only the terminal gate can stop it; key starts no child either way
  const clean = Object.fromEntries(Object.entries(process.env).filter(([k, v]) => !AGENT_MARKERS.some((m) => m.toLowerCase() === k.toLowerCase()) && !(k.toLowerCase() === 'term' && v === 'dumb')));
  const r = spawnSync(process.execPath, [path.join(SETUP, 'setup.mjs'), 'key', 'openai'], { encoding: 'utf8', env: { ...clean, AI_BRIDGE_HOME: T }, stdio: ['pipe', 'pipe', 'pipe'] });
  ok(r.status === 2 && r.stdout.trim() === GATE_LINE, 'node setup.mjs key openai from a pipe with no agent marker: the terminal gate alone stops it, exit 2', `${r.status} ${r.stdout} ${r.stderr}`);
  const help = execFileSync(process.env.ComSpec || 'cmd.exe', ['/d', '/c', path.join(SETUP, 'setup.cmd'), 'help'], { cwd: os.tmpdir(), encoding: 'utf8' });
  ok(Object.keys(COMMANDS).every((k) => help.includes(`setup.cmd ${k}`)), 'setup.cmd help from another folder (%~dp0): all commands listed');
  ok(fs.readFileSync(path.join(SETUP, 'start-bridge.cmd'), 'utf8').replace(/\r\n/g, '\n') === '@echo off\nnode "%~dp0..\\ai-bridge\\bridge.mjs" %*\n' && fs.existsSync(path.join(SETUP, '..', 'ai-bridge', 'bridge.mjs')), 'start-bridge.cmd runs ..\\ai-bridge\\bridge.mjs from its own folder');
  ok(nodeProblem('23.11.0') === 'Node 24 이상이 필요합니다(지금 v23.11.0).' && nodeProblem('24.0.0') === null, 'Node 23 stops with the line, 24 passes');
  const doc = fs.readFileSync(path.join(SETUP, 'INSTALL.md'), 'utf8');
  const named = [...doc.matchAll(/SETUP ([\w-]+)/g)].map((m) => m[1]);
  ok(named.length >= 8 && named.every((k) => COMMANDS[k] || k === 'help'), `INSTALL.md: every SETUP command it names exists (${[...new Set(named)].join(', ')})`, named.filter((k) => !COMMANDS[k] && k !== 'help').join(','));
  ok(/Windows x64만 지원/.test(doc) && /secrets\.dat/.test(doc) && /\[사용자에게 넘김\]/.test(doc), 'INSTALL.md: x64 only, the secret files not opened, steps handed to the user');
  const userSteps = doc.split(/^## /m).filter((s) => s.split('\n')[0].includes('[사용자에게 넘김]'));
  const full = userSteps.flatMap((s) => [...s.matchAll(/setup\.cmd" (\w+)/g)].map((m) => m[1]));
  const said = userSteps.map((s) => (s.split('- 전할 말')[1] || '').split('- 확인')[0]);
  ok(userSteps.length >= 6 && said.every((t) => t && !t.includes('SETUP')) && full.length >= 4 && full.every((k) => COMMANDS[k]), `INSTALL.md: steps handed to the user give the full command, never SETUP (${[...new Set(full)].join(', ')})`);
  ok(/PowerShell: `& "\$env:LOCALAPPDATA/.test(doc) && /cmd[^\n]*: `"%LOCALAPPDATA%/.test(doc) && !/npm config/.test(doc) && /값은 묻지 않는다/.test(doc), 'INSTALL.md: SETUP in PowerShell and cmd form, no npm settings to change, key values never asked');
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `SETUP: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
