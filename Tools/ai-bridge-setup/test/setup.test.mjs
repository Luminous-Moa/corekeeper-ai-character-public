// setup.mjs commands that authenticate or store secrets, with stand-ins (test/fake-cli of the bridge, a recorded child
// starter, a fake terminal) in a temporary AI_BRIDGE_HOME; DPAPI is the real one on fake values. The two gates (no
// terminal; an agent marker) stop login / key before anything starts; login claude runs `claude auth login` in the
// bridge's dedicated CLAUDE_CONFIG_DIR with updates off and checks `claude auth status` without storing any token in
// secrets.dat; forget claude runs `claude auth logout` and cleans any legacy `claude_token`. Also: hidden input on a
// fake raw terminal, forget, the real entry run without a terminal, setup.cmd from another folder, start-bridge.cmd,
// the Node check, and every setup.cmd command INSTALL.md names exists.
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
const { makeCtx, readHidden, GATE_LINE, AGENT_MARKERS } = await import('../setup/common.mjs');
const { main, COMMANDS, nodeProblem } = await import('../setup.mjs');
const { readSecrets, writeSecrets, hasLegacyClaudeToken } = await import('../../ai-bridge/llm/secrets.mjs');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

const FAKE = path.join(SETUP, '..', 'ai-bridge', 'test', 'fake-cli');
const bins = { claude: [process.execPath, path.join(FAKE, 'claude.mjs')], codex: [process.execPath, path.join(FAKE, 'codex.mjs')] };
const TOKEN = 'sk-ant-oat01-FAKEsetup_test_token_0123456789abcdefXYZ';
const KEY = 'sk-proj-FAKEsetup_test_key_000000000000000000';
const tty = () => Object.assign(new PassThrough(), { isTTY: true, isRaw: false, setRawMode(v) { this.isRaw = v; } });
// a context with a fake terminal; spawned children are recorded (claude auth login, codex login), hidden input answered
function ctxOf({ isTTY = true, env = {}, answers = [], home = T, bins: binsOver = bins, spawnCode = 0 } = {}) {
  const lines = [], spawned = [], stdout = Object.assign(new PassThrough(), { isTTY }), written = [];
  stdout.on('data', (d) => written.push(String(d)));
  const stdin = Object.assign(new PassThrough(), { isTTY });
  const ctx = makeCtx({ env: { ...env, AI_BRIDGE_HOME: home }, home, stdin, stdout, bins: binsOver, out: (l) => lines.push(l),
    spawnInherit: async (bin, args, o) => { spawned.push({ bin, args, env: o?.env }); return spawnCode; },
    readHidden: async () => answers.shift() ?? null });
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

// ---------------------------------------------------------------- login claude (`claude auth login` in dedicated CLAUDE_CONFIG_DIR)
{
  const c = ctxOf({ env: { PATH: process.env.PATH, SystemRoot: process.env.SystemRoot, ANTHROPIC_API_KEY: 'x', CLAUDE_CODE_OAUTH_TOKEN: 'from-parent' } });
  const code = await main(['login', 'claude'], c.ctx);
  const st = c.spawned.find((s) => s.args.join(' ') === 'auth login');
  ok(code === 0 && st && JSON.stringify(st.bin) === JSON.stringify(bins.claude), 'login claude: `auth login` started with the pinned binary', c.lines.join(' | '));
  ok(st?.env.DISABLE_UPDATES === '1' && st.env.CLAUDE_CONFIG_DIR === path.join(T, 'claude-config') && !('CLAUDE_CODE_OAUTH_TOKEN' in st.env) && !('ANTHROPIC_API_KEY' in st.env),
    'login claude env: updates off, own config folder, no OAuth token, no parent key', JSON.stringify(st?.env));
  ok(c.lines.at(-1) === 'claude 로그인 확인됨. 브리지가 켜져 있으면 다시 시작해 주세요.', 'login claude: auth status ok line with bridge restart hint', c.lines.at(-1));
  const s = await readSecrets(T);
  ok(!hasLegacyClaudeToken(s), 'login claude: does not store any claude_token in secrets.dat');

  // login claude success automatically cleans legacy claude_token and advises restarting the bridge
  await writeSecrets(T, { claude_token: { value: TOKEN, saved: '2026-12-04' } });
  const cleanC = ctxOf();
  const cleanCode = await main(['login', 'claude'], cleanC.ctx);
  ok(cleanCode === 0 && cleanC.lines.includes('예전 claude_token을 정리했습니다.')
    && cleanC.lines.at(-1) === 'claude 로그인 확인됨. 브리지가 켜져 있으면 다시 시작해 주세요.'
    && !hasLegacyClaudeToken(await readSecrets(T)),
    'login claude: auto-cleans legacy claude_token on success and advises bridge restart', cleanC.lines.join(' | '));

  // login claude non-zero or null exit while existing authStatus is still ok: exit 1 + existing login kept notice
  const abortC = ctxOf({ spawnCode: 1 });
  const abortCode = await main(['login', 'claude'], abortC.ctx);
  ok(abortCode === 1 && abortC.lines.at(-1) === 'claude 새 로그인은 완료되지 않았고 기존 로그인이 유지됩니다(exit 1).',
    'login claude exit 1 with existing ok auth: fails with exit 1 and keeps existing login notice', abortC.lines.join(' | '));
  const nullC = ctxOf({ spawnCode: null });
  const nullCode = await main(['login', 'claude'], nullC.ctx);
  ok(nullCode === 1 && nullC.lines.at(-1) === 'claude 새 로그인은 완료되지 않았고 기존 로그인이 유지됩니다(exit 실행 실패).',
    'login claude exit null with existing ok auth: fails with exit 1 and spawn failure notice', nullC.lines.join(' | '));

  const authFile = path.join(T, 'fake-auth.json');
  fs.writeFileSync(authFile, JSON.stringify({ loggedIn: false }));
  try {
    const failC = ctxOf();
    const failCode = await main(['login', 'claude'], failC.ctx);
    ok(failCode === 1 && /claude 로그인 확인 안 됨\(exit 0\): not logged in: claude 로그인 필요 — setup\.cmd login claude/.test(failC.lines.at(-1) || ''),
      'login claude when auth status is logged out: exit 1 with login guidance', failC.lines.join(' | '));
    const failExitC = ctxOf({ spawnCode: 1 });
    const failExitCode = await main(['login', 'claude'], failExitC.ctx);
    ok(failExitCode === 1 && /claude 로그인 확인 안 됨\(exit 1\): not logged in: claude 로그인 필요 — setup\.cmd login claude/.test(failExitC.lines.at(-1) || ''),
      'login claude exit 1 when auth status is logged out: exit 1 with exit code and detail', failExitC.lines.join(' | '));
  } finally { fs.rmSync(authFile, { force: true }); }
}

// ---------------------------------------------------------------- forget claude (logout + legacy claude_token cleanup) & broken store
{
  const logoutMarker = path.join(T, 'fake-logout-ran.json');
  fs.rmSync(logoutMarker, { force: true });
  await writeSecrets(T, { claude_token: { value: TOKEN, saved: '2026-12-04' } });
  const fc1 = ctxOf({ isTTY: false, env: { PATH: process.env.PATH, SystemRoot: process.env.SystemRoot, ANTHROPIC_API_KEY: 'x' } });
  ok(await main(['forget', 'claude'], fc1.ctx) === 0 && fc1.lines.at(-1) === 'claude 로그아웃 및 예전 claude_token 지움.'
    && fs.existsSync(logoutMarker) && !hasLegacyClaudeToken(await readSecrets(T)),
    'forget claude (no terminal needed): runs `claude auth logout` and removes legacy claude_token', fc1.lines.join(' | '));
  const logEnv = JSON.parse(fs.readFileSync(logoutMarker, 'utf8'));
  ok(logEnv.CLAUDE_CONFIG_DIR === path.join(T, 'claude-config') && logEnv.DISABLE_UPDATES === '1' && !logEnv.names.includes('ANTHROPIC_API_KEY'),
    'forget claude logout env: dedicated CLAUDE_CONFIG_DIR, updates off, whitelisted', JSON.stringify(logEnv));

  fs.rmSync(logoutMarker, { force: true });
  const fc2 = ctxOf({ isTTY: false });
  ok(await main(['forget', 'claude'], fc2.ctx) === 0 && fc2.lines.at(-1) === 'claude 로그아웃함.' && fs.existsSync(logoutMarker),
    'forget claude without legacy token: logs out cleanly', fc2.lines.join(' | '));

  // Missing claude binary without claude-config dir still cleans legacy claude_token cleanly (exit 0)
  const noCfgHome = path.join(T, 'forget-nobin-nocfg');
  await writeSecrets(noCfgHome, { claude_token: { value: TOKEN, saved: '2026-12-04' } });
  const noBin = { claude: path.join(T, 'missing-claude.exe'), codex: bins.codex };
  const fcNoBin = ctxOf({ isTTY: false, home: noCfgHome, bins: noBin });
  ok(await main(['forget', 'claude'], fcNoBin.ctx) === 0 && fcNoBin.lines.at(-1) === '예전 claude_token 지움(claude 실행 파일 없음).'
    && !hasLegacyClaudeToken(await readSecrets(noCfgHome)),
    'forget claude without binary and without claude-config cleans legacy claude_token cleanly', fcNoBin.lines.join(' | '));

  // Missing claude binary with existing claude-config dir: warns CLI logout was not performed, exits 1, still cleans legacy claude_token
  const cfgHome = path.join(T, 'forget-nobin-cfg');
  fs.mkdirSync(path.join(cfgHome, 'claude-config'), { recursive: true });
  await writeSecrets(cfgHome, { claude_token: { value: TOKEN, saved: '2026-12-04' } });
  const fcNoBinCfg = ctxOf({ isTTY: false, home: cfgHome, bins: noBin });
  ok(await main(['forget', 'claude'], fcNoBinCfg.ctx) === 1
    && fcNoBinCfg.lines.some((l) => l.includes('claude 실행 파일이 없어 CLI 로그아웃은 수행하지 못했습니다(') && l.includes('재설치 후 setup.cmd forget claude를 다시 실행하세요.'))
    && fcNoBinCfg.lines.includes('예전 claude_token 지움.')
    && !hasLegacyClaudeToken(await readSecrets(cfgHome)),
    'forget claude without binary when claude-config exists: exits 1 with warning and still cleans legacy claude_token', fcNoBinCfg.lines.join(' | '));

  // Logout returning non-zero with "Not logged in" still succeeds; unexpected error masks leaked tokens, still cleans legacy token, and exits 1
  const failFile = path.join(T, 'fake-logout-fail.txt');
  fs.writeFileSync(failFile, 'Not logged in\n');
  try {
    const fcAlready = ctxOf({ isTTY: false });
    ok(await main(['forget', 'claude'], fcAlready.ctx) === 0 && fcAlready.lines.at(-1) === 'claude 로그아웃함.',
      'forget claude tolerates non-zero "Not logged in" from auth logout', fcAlready.lines.join(' | '));
    fs.writeFileSync(failFile, 'unexpected disk error\n');
    const fcErr = ctxOf({ isTTY: false });
    ok(await main(['forget', 'claude'], fcErr.ctx) === 1 && /claude 로그아웃 실패/.test(fcErr.lines.at(-1) || ''),
      'forget claude surfaces unexpected auth logout failure as exit 1', fcErr.lines.join(' | '));

    await writeSecrets(T, { claude_token: { value: TOKEN, saved: '2026-12-04' } });
    fs.writeFileSync(failFile, `logout failed for token ${TOKEN} on stderr\n`);
    const fcLeakErr = ctxOf({ isTTY: false });
    const fcLeakCode = await main(['forget', 'claude'], fcLeakErr.ctx);
    const fcLeakText = fcLeakErr.lines.join('\n');
    ok(fcLeakCode === 1 && fcLeakText.includes('claude 로그아웃 실패(exit 1):') && fcLeakText.includes('[redacted]')
      && !fcLeakText.includes(TOKEN) && fcLeakErr.lines.includes('예전 claude_token 지움.')
      && !hasLegacyClaudeToken(await readSecrets(T)),
      'forget claude when auth logout fails: masks token in stderr, still removes legacy claude_token, and exits 1', fcLeakErr.lines.join(' | '));
  } finally { fs.rmSync(failFile, { force: true }); }

  const H = path.join(T, 'broken-home'); fs.mkdirSync(H, { recursive: true }); fs.writeFileSync(path.join(H, 'secrets.dat'), Buffer.from('not ours').toString('base64'));
  const k = ctxOf({ answers: [KEY], home: H });
  const fcBroken = ctxOf({ home: H });
  ok(await main(['key', 'openai'], k.ctx) === 1 && /비밀값 저장소를 열지 못함/.test(k.lines.at(-1)) && await main(['forget', 'claude'], fcBroken.ctx) === 1 && /비밀값 저장소를 열지 못함/.test(fcBroken.lines.at(-1)),
    'key / forget on a broken store: one line, exit 1');
  const lcBroken = ctxOf({ home: H });
  const lcBrokenCode = await main(['login', 'claude'], lcBroken.ctx);
  ok(lcBrokenCode === 1 && lcBroken.lines.length === 3
    && lcBroken.lines[0] === 'claude 로그인은 확인됐지만 비밀값 저장소를 열지 못해 예전 claude_token 정리를 마치지 못했습니다.'
    && /비밀값 저장소를 열지 못함/.test(lcBroken.lines[1] || '')
    && lcBroken.lines[2] === '위 저장소 문제를 해결한 뒤 브리지를 시작해 주세요.'
    && !lcBroken.lines.some((l) => l.includes('브리지가 켜져 있으면 다시 시작해 주세요.')),
    'login claude on a broken store: exits 1 with store error and no restart hint even when auth succeeds', lcBroken.lines.join(' | '));
}

// ---------------------------------------------------------------- login codex, key, forget
{
  const c = ctxOf({ env: { CODEX_HOME: 'C:/elsewhere' } });
  const code = await main(['login', 'codex', '--device-auth'], c.ctx);
  ok(code === 0 && c.spawned[0].args.join(' ') === 'login --device-auth' && c.spawned[0].env.CODEX_HOME === path.join(T, 'codex-home') && c.lines.at(-1) === 'codex 로그인 확인됨(ChatGPT).', 'login codex: codex login in the bridge CODEX_HOME, then login status', c.lines.join(' | '));
  const k = ctxOf({ answers: ['short', KEY] });
  ok(await main(['key', 'openai'], k.ctx) === 0 && (await readSecrets(T)).openai_key?.value === KEY && !k.lines.join('\n').includes(KEY) && k.lines.at(-1)?.includes('브리지가 켜져 있으면 다시 시작해 주세요.'), 'key openai: asked again on a short value, stored, not printed, advises bridge restart', k.lines.join(' | '));
  const f = ctxOf({ isTTY: false });
  ok(await main(['forget', 'openai'], f.ctx) === 0 && f.lines[0] === 'openai 지움.' && !(await readSecrets(T)).openai_key, 'forget openai (no terminal needed): taken out');
  ok(await main(['forget', 'openai'], f.ctx) === 0 && f.lines[1] === 'openai: 저장된 것 없음.', 'forget again: nothing there');
  const kg = ctxOf({ answers: ['AIzaSyFAKEsetup_gemini_key_0123456789abcdef'] });
  ok(await main(['key', 'gemini'], kg.ctx) === 0 && (await readSecrets(T)).gemini_key?.value === 'AIzaSyFAKEsetup_gemini_key_0123456789abcdef' && !kg.lines.join('\n').includes('AIzaSyFAKE') && kg.lines.at(-1)?.includes('브리지가 켜져 있으면 다시 시작해 주세요.'), 'key gemini: stored, not printed, advises bridge restart', kg.lines.join(' | '));
  const fg = ctxOf({ isTTY: false });
  ok(await main(['forget', 'gemini'], fg.ctx) === 0 && fg.lines[0] === 'gemini 지움.' && !(await readSecrets(T)).gemini_key, 'forget gemini: taken out');
  const lq = ctxOf({ answers: ['FAKEsetup_liquid_key_0123456789'] });
  ok(await main(['key', 'liquid'], lq.ctx) === 0 && (await readSecrets(T)).liquid_key?.value === 'FAKEsetup_liquid_key_0123456789' && !lq.lines.join('\n').includes('FAKEsetup_liquid') && await main(['forget', 'liquid'], ctxOf({ isTTY: false }).ctx) === 0 && !(await readSecrets(T)).liquid_key, 'key liquid: stored, not printed; forget liquid: taken out', lq.lines.join(' | '));
  ok(await main(['key', 'unknown'], ctxOf().ctx) === 1 && await main(['login', 'grok'], ctxOf().ctx) === 1, 'unknown key / login names: usage, exit 1');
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
}

// ---------------------------------------------------------------- the real entry, the .cmd files, Node check, INSTALL.md
{
  // the real entry with no agent marker at all, so only the terminal gate can stop it; key starts no child either way
  const clean = Object.fromEntries(Object.entries(process.env).filter(([k, v]) => !AGENT_MARKERS.some((m) => m.toLowerCase() === k.toLowerCase()) && !(k.toLowerCase() === 'term' && v === 'dumb')));
  const r = spawnSync(process.execPath, [path.join(SETUP, 'setup.mjs'), 'key', 'openai'], { encoding: 'utf8', env: { ...clean, AI_BRIDGE_HOME: T }, stdio: ['pipe', 'pipe', 'pipe'] });
  ok(r.status === 2 && r.stdout.trim() === GATE_LINE, 'node setup.mjs key openai from a pipe with no agent marker: the terminal gate alone stops it, exit 2', `${r.status} ${r.stdout} ${r.stderr}`);
  const help = execFileSync(process.env.ComSpec || 'cmd.exe', ['/d', '/c', path.join(SETUP, 'setup.cmd'), 'help'], { cwd: os.tmpdir(), encoding: 'utf8' });
  ok(Object.keys(COMMANDS).every((k) => help.includes(`setup.cmd ${k}`)), 'setup.cmd help from another folder (%~dp0): all commands listed');
  ok(help.includes('role:exploreDir') && help.includes('role:bossTactic') && help.includes('role:moveTactic') && help.includes('role:precisionTactic') && (help.match(/\| liquid/g) || []).length === 2, 'help names the roles exploreDir, bossTactic and moveTactic and the key liquid (key, forget)');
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
  ok(/PowerShell: `& "/.test(doc) && /cmd[^\n]*: `"/.test(doc) && !/npm config/.test(doc) && /값은 묻지 않는다/.test(doc), 'INSTALL.md: SETUP in PowerShell and cmd form, no npm settings to change, key values never asked');
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `SETUP: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
