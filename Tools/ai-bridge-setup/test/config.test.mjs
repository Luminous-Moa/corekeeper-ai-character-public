// setup.mjs set / status in a temporary AI_BRIDGE_HOME with stand-in CLIs (no model is called): set writes
// one character or role checked with the bridge's rules and keeps the other keys;
// status shows the table, each way's binary, version against tested-versions.json, login, keys there or not,
// legacy claude_token cleanup hint when present — and never a secret value.
// Run: node test/config.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url)), SETUP = path.join(HERE, '..');
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'setup-config-test-'));
// the temporary folder goes even when the run stops early (a failed check that throws, Ctrl+C)
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
process.once('SIGINT', () => process.exit(130));
delete process.env.AI_BRIDGE_CONFIG;   // a developer shell's real config is never written by these tests
process.env.AI_BRIDGE_HOME = T;
const { makeCtx } = await import('../setup/common.mjs');
const { main } = await import('../setup.mjs');
const { putSecret, writeSecrets } = await import('../../ai-bridge/llm/secrets.mjs');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
const FAKE = path.join(SETUP, '..', 'ai-bridge', 'test', 'fake-cli');
const bins = { claude: [process.execPath, path.join(FAKE, 'claude.mjs')], codex: [process.execPath, path.join(FAKE, 'codex.mjs')] };
const run = async (argv, over = {}) => { const lines = []; const code = await main(argv, makeCtx({ env: { ...process.env, AI_BRIDGE_HOME: T }, home: T, bins, out: (l) => lines.push(l), ...over })); return { code, lines }; };
const cfgFile = path.join(T, 'config.json'), cfg = () => JSON.parse(fs.readFileSync(cfgFile, 'utf8'));

// ---------------------------------------------------------------- set
fs.writeFileSync(cfgFile, JSON.stringify({ memTime: false }));
{
  const r = await run(['set', 'gpt', 'openai-api', 'gpt-6.1-terra', 'medium']);
  ok(r.code === 0 && same(cfg(), { memTime: false, characters: { gpt: { way: 'openai-api', model: 'gpt-6.1-terra', effort: 'medium' } } }), 'set gpt openai-api …: written, other keys kept', JSON.stringify(cfg()));
  ok(r.lines.some((l) => /^ {2}gpt +openai-api +gpt-6\.1-terra medium$/.test(l)), 'set prints the table line');
  const r2 = await run(['set', 'role:front', 'anthropic-api']);
  ok(r2.code === 0 && same(cfg().roles, { front: { way: 'anthropic-api', model: 'claude-sonnet-5-5', effort: 'low' } }), 'set role:front anthropic-api (way only): Sonnet low');
  for (const [who, way, model] of [['gpt', 'claude-cli', 'claude-sonnet-5-5'], ['claude', 'openai-api', 'gpt-6.1-terra'], ['gemini', 'gemini-api', 'gemini-4-helium'], ['role:front', 'codex-cli', 'gpt-6.1-terra'], ['role:roleCheck', 'anthropic-api', 'claude-sonnet-5-5']]) {
    const x = await run(['set', who, way]);
    const e = who.startsWith('role:') ? cfg().roles[who.slice(5)] : cfg().characters[who];
    ok(x.code === 0 && same(e, { way, model, effort: 'low' }) && !x.lines.some((l) => /^경고/.test(l)), `set ${who} ${way} (way only): ${model} low, no other company's model left`, JSON.stringify(e));
  }
  const dec = await run(['set', 'role:exploreDir', 'gemini-decision', 'gemini-decision-1']), decEntry = cfg().roles.exploreDir;
  const decBoss = await run(['set', 'role:bossTactic', 'liquid-decision', 'd1.3-ultra']), decBossEntry = cfg().roles.bossTactic;
  const pt = await run(['set', 'role:precisionTactic', 'celeris-decision', 'celeris-1.1-decision', 'none']);
  ok(pt.code === 0 && same(cfg().roles.precisionTactic, { way: 'celeris-decision', model: 'celeris-1.1-decision', effort: 'none' })
    && (await run(['set', 'role:precisionTactic', 'claude-cli'])).code === 1, 'precisionTactic only accepts a decision way');
  const decMove = await run(['set', 'role:moveTactic', 'celeris-decision']), decMoveEntry = cfg().roles.moveTactic;
  const other = await run(['set', 'role:front', 'gemini-decision', 'gemini-decision-1']);
  ok(dec.code === 0 && same(decEntry, { way: 'gemini-decision', model: 'gemini-decision-1', effort: 'none' }) && dec.lines.some((l) => /^ {2}role:exploreDir +gemini-decision +gemini-decision-1 none$/.test(l))
    && decBoss.code === 0 && same(decBossEntry, { way: 'liquid-decision', model: 'd1.3-ultra', effort: 'none' }) && decBoss.lines.some((l) => /^ {2}role:bossTactic +liquid-decision +d1\.3-ultra none$/.test(l))
    && decMove.code === 0 && same(decMoveEntry, { way: 'celeris-decision', model: 'celeris-1.1-decision', effort: 'none' }) && decMove.lines.some((l) => /^ {2}role:moveTactic +celeris-decision +celeris-1\.1-decision none$/.test(l))
    && other.code === 1 && /role:exploreDir·role:bossTactic·role:moveTactic·role:precisionTactic에서만/.test(other.lines.join()), 'set role:exploreDir / role:bossTactic / role:moveTactic decision model (no effort): the way\'s effort; another role is refused', other.lines.join(' | '));
  await run(['set', 'role:bossTactic', 'claude-cli', 'claude-haiku-5-5', 'low']);
  await run(['set', 'role:moveTactic', 'claude-cli', 'claude-haiku-5-5', 'low']);
  const back = await run(['set', 'role:exploreDir', 'claude-cli', 'claude-haiku-5-5']), again = await run(['set', 'role:exploreDir', 'claude-cli', 'claude-haiku-5-5', 'high']), keepEffort = await run(['set', 'role:exploreDir', 'claude-cli', 'claude-sonnet-5-5']);
  ok(back.code === 0 && again.code === 0 && keepEffort.code === 0 && same(cfg().roles.exploreDir, { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'high' }), 'set with a model on the same way keeps the effort', JSON.stringify(cfg().roles.exploreDir));
  await run(['set', 'role:exploreDir', 'claude-cli', 'claude-haiku-5-5', 'low']);
  await run(['set', 'claude', 'claude-cli']); await run(['set', 'gemini', 'codex-cli']); await run(['set', 'role:front', 'claude-cli']); await run(['set', 'role:roleCheck', 'claude-cli']);
  const mis = await run(['set', 'gpt', 'claude-cli', 'gpt-6.1-terra']);
  ok(mis.code === 0 && mis.lines.includes('경고: gpt — gpt-6.1-terra은 claude-cli(Anthropic)의 모델 이름 같지 않음'), 'set with a model of the other company: saved, with a warning', mis.lines.join(' | '));
  await run(['set', 'gpt', 'codex-cli']);
  const before = fs.readFileSync(cfgFile, 'utf8');
  const bad = await run(['set', 'gpt', 'codex-cli', 'gpt-6.1-terra', 'max']);
  ok(bad.code === 1 && /codex-cli에 없는 강도 "max"/.test(bad.lines.join()) && fs.readFileSync(cfgFile, 'utf8') === before, 'set with an effort the way lacks: refused, file unchanged', bad.lines.join());
  ok((await run(['set', 'bob', 'codex-cli'])).code === 1 && (await run(['set'])).code === 1, 'set an unknown member / without arguments: refused');
}

// ---------------------------------------------------------------- status
{
  fs.writeFileSync(cfgFile, '{}');
  const TOKEN = 'sk-ant-oat01-FAKEstatus_token_0123456789abcdef', OKEY = 'sk-proj-FAKEstatus_key_00000000000000000';
  const authFile = path.join(T, 'fake-auth.json');
  fs.writeFileSync(authFile, JSON.stringify({ loggedIn: false }));
  const loggedOut = await run(['status']);
  ok(loggedOut.code === 1 && loggedOut.lines.some((l) => /^ {2}claude-cli: 실행 파일 2\.1\.335\(확인된 판\), not logged in: claude 로그인 필요 — setup\.cmd login claude$/.test(l)),
    'status when claude logged out: binary at the tested version, login required, not ready', loggedOut.lines.join(' | '));
  fs.rmSync(authFile, { force: true });

  await putSecret(T, 'openai_key', OKEY, { saved: '2026-12-01' });
  const r = await run(['status'], { now: () => new Date('2026-12-05T00:00:00') });
  const text = r.lines.join('\n');
  ok(r.code === 0 && text.includes('claude-cli: 실행 파일 2.1.335(확인된 판), 로그인 확인됨'), 'status: claude-cli line as INSTALL.md expects', text);
  ok(text.includes('codex-cli: 실행 파일 0.167.0-alpha.4.1(확인된 판), ChatGPT 로그인') && /openai-api: SDK \S+, 키 있음\(받은 날 2026-12-01\)/.test(text) && text.includes('anthropic-api: SDK') && text.includes('gemini-api: 내장 fetch, 키 없음') && text.includes('liquid-decision: 내장 fetch, 키 없음') && text.includes('celeris: 키 없음'), 'status: codex login, SDK versions, gemini-api built-in fetch, keys there or not');
  ok(!text.includes('순정 확인') && !text.includes('예전 claude_token') && text.includes('모든 연결 준비됨') && text.includes('정밀행동 (role:precisionTactic): 비활성') && r.lines.includes('심층:'), 'status: default config shows 심층:, no verify line, no legacy hint when clean, all ready');
  ok(!text.includes(TOKEN) && !text.includes(OKEY), 'status: no secret value');

  // Legacy claude_token still in secrets.dat produces a cleanup hint (without printing the value)
  await writeSecrets(T, { openai_key: { value: OKEY, saved: '2026-12-01' }, claude_token: { value: TOKEN, saved: '2026-12-04' } });
  const withLegacy = await run(['status']);
  const legacyText = withLegacy.lines.join('\n');
  ok(withLegacy.code === 0 && legacyText.includes('참고: 예전 claude_token이 secrets.dat에 남아 있습니다 — setup.cmd login claude로 다시 로그인하면 자동 정리됩니다(setup.cmd forget claude는 현재 claude 로그인도 함께 해제합니다).') && !legacyText.includes(TOKEN),
    'status: legacy claude_token shows cleanup hint without printing value', legacyText);
  await writeSecrets(T, { openai_key: { value: OKEY, saved: '2026-12-01' } });

  // Corrupted secrets.dat fails status with exit 1 even when CLI ways are logged in
  const brokenHome = path.join(T, 'broken-secrets-status');
  fs.mkdirSync(brokenHome, { recursive: true });
  fs.writeFileSync(path.join(brokenHome, 'config.json'), '{}');
  fs.writeFileSync(path.join(brokenHome, 'secrets.dat'), Buffer.from('not dpapi').toString('base64'));
  const stBroken = await run(['status'], { home: brokenHome, env: { ...process.env, AI_BRIDGE_HOME: brokenHome } });
  const brokenText = stBroken.lines.join('\n');
  ok(stBroken.code === 1 && brokenText.includes('비밀값을 읽지 못함:')
    && stBroken.lines.at(-1) === '준비 안 됨: 비밀값 저장소(secrets.dat)를 열지 못함 — 위 오류를 해결하세요'
    && !brokenText.includes('모든 연결 준비됨'),
    'status with corrupted secrets.dat: exits 1 even when CLI ways are logged in', stBroken.lines.slice(-4).join(' | '));
  fs.writeFileSync(cfgFile, JSON.stringify({ characters: { gpt: { way: 'claude-cli', model: 'gpt-6.1-terra' } } }));
  const st = await run(['status']);
  ok(st.code === 1 && st.lines.includes('경고: gpt — gpt-6.1-terra은 claude-cli(Anthropic)의 모델 이름 같지 않음') && st.lines.at(-1) === '연결은 준비됨, 모델 확인 필요(위 경고)', 'status with a model of the other company: the warning instead of "모든 연결 준비됨", exit 1', st.lines.slice(-3).join(' | '));
  fs.writeFileSync(cfgFile, JSON.stringify({ upperStrategy: { on: true, byMember: { gemini: { way: 'gemini-api' } } } }));
  const stStratMiss = await run(['status']);
  ok(stStratMiss.code === 1 && stStratMiss.lines.at(-1) === '준비 안 됨: gemini-api'
    && stStratMiss.lines.includes('심층:')
    && stStratMiss.lines.some((l) => /^ {2}claude +claude-cli +claude-opus-5-6 medium$/.test(l))
    && stStratMiss.lines.some((l) => /^ {2}gpt +codex-cli +gpt-6\.2-sol medium$/.test(l))
    && stStratMiss.lines.some((l) => /^ {2}gemini +gemini-api +gemini-4-neon medium$/.test(l)),
    'status with active upperStrategy prints 심층: model/effort table and flags missing gemini-api key (exit 1)', stStratMiss.lines.join(' | '));
  fs.writeFileSync(cfgFile, JSON.stringify({ upperStrategy: { on: false, byMember: { gemini: { way: 'gemini-api' } } } }));
  const stStratOff = await run(['status']);
  ok(stStratOff.code === 0 && stStratOff.lines.at(-1) === '모든 연결 준비됨' && !stStratOff.lines.includes('심층:'),
    'status with inactive upperStrategy omits 심층: section and does not require gemini-api (exit 0)', stStratOff.lines.slice(-3).join(' | '));
  const logsDir = path.join(T, 'logs');
  fs.mkdirSync(logsDir, { recursive: true });
  fs.writeFileSync(cfgFile, JSON.stringify({ upperStrategy: { on: true, byMember: { gemini: { way: 'gemini-api' } } } }));
  fs.writeFileSync(path.join(logsDir, 'upper-strategy.off'), '');
  const stMarkOff = await run(['status']);
  ok(stMarkOff.code === 0 && stMarkOff.lines.at(-1) === '모든 연결 준비됨' && !stMarkOff.lines.includes('심층:') && !stMarkOff.lines.some((l) => l.includes('준비 안 됨')), 'status with upper-strategy.off overrides upperStrategy.on: true and omits 심층: (exit 0)', stMarkOff.lines.slice(-3).join(' | '));
  fs.rmSync(path.join(logsDir, 'upper-strategy.off'), { force: true });
  fs.writeFileSync(cfgFile, JSON.stringify({ upperStrategy: { on: false, byMember: { gemini: { way: 'gemini-api', effort: 'high' } } } }));
  fs.writeFileSync(path.join(logsDir, 'upper-strategy.on'), '');
  const stMarkOn = await run(['status']);
  ok(stMarkOn.code === 1 && stMarkOn.lines.at(-1) === '준비 안 됨: gemini-api'
    && stMarkOn.lines.includes('심층:')
    && stMarkOn.lines.some((l) => /^ {2}gemini +gemini-api +gemini-4-neon high$/.test(l)),
    'status with upper-strategy.on overrides upperStrategy.on: false, prints 심층: with overridden effort, and flags missing gemini_key (exit 1)', stMarkOn.lines.join(' | '));
  fs.rmSync(path.join(logsDir, 'upper-strategy.on'), { force: true });

  // Invalid upperStrategy effort fails status (not silently ready), and cross-company upperStrategy model warns
  fs.writeFileSync(cfgFile, JSON.stringify({ upperStrategy: { on: true, members: ['claude', 'gpt'], byMember: { claude: { effort: 'none' } } } }));
  const stStratBadEffort = await run(['status']);
  ok(stStratBadEffort.code === 1
    && stStratBadEffort.lines.some((l) => /claude +claude-cli +claude-opus-5-6 none \[설정 오류: effort:/.test(l))
    && /준비 안 됨: .*심층\.claude\(effort:/.test(stStratBadEffort.lines.at(-1) || ''),
    'status flags invalid upperStrategy effort as not ready (exit 1)', stStratBadEffort.lines.join(' | '));
  fs.writeFileSync(cfgFile, JSON.stringify({ upperStrategy: { on: true, members: ['claude'], byMember: { claude: { model: 'gpt-6.2-sol' } } } }));
  const stStratWarn = await run(['status']);
  ok(stStratWarn.code === 1
    && stStratWarn.lines.includes('경고: 심층.claude — gpt-6.2-sol은 claude-cli(Anthropic)의 모델 이름 같지 않음')
    && stStratWarn.lines.at(-1) === '연결은 준비됨, 모델 확인 필요(위 경고)',
    'status warns on mismatched company model in upperStrategy (exit 1)', stStratWarn.lines.join(' | '));
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `SETUP CONFIG: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
