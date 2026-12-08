// setup.mjs set / migrate / status in a temporary AI_BRIDGE_HOME with stand-in CLIs (no model is called): set writes
// one character or role checked with the bridge's rules and keeps the other keys; migrate turns the development PC's
// old agents / seats / bins / roleCheck into characters / roles (the running config of today gives the defaults back);
// status shows the table, each way's binary, version against tested-versions.json, login, token day and expiry, keys
// there or not, the last verify — and never a secret value.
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
const { migrated } = await import('../setup/table-cmd.mjs');
const { defaults } = await import('../../ai-bridge/llm/table.mjs');
const { putSecret } = await import('../../ai-bridge/llm/secrets.mjs');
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
  ok(r2.code === 0 && same(cfg().roles, { front: { way: 'anthropic-api', model: 'claude-opus-5-5', effort: 'low' } }), 'set role:front anthropic-api (way only): the role default for that way (an Opus)');
  for (const [who, way, model] of [['gpt', 'claude-cli', 'claude-sonnet-5-5'], ['claude', 'openai-api', 'gpt-6.1-terra'], ['role:front', 'codex-cli', 'gpt-6.1-terra'], ['role:roleCheck', 'anthropic-api', 'claude-sonnet-5-5']]) {
    const x = await run(['set', who, way]);
    const e = who.startsWith('role:') ? cfg().roles[who.slice(5)] : cfg().characters[who];
    ok(x.code === 0 && same(e, { way, model, effort: 'low' }) && !x.lines.some((l) => /^경고/.test(l)), `set ${who} ${way} (way only): ${model} low, no other company's model left`, JSON.stringify(e));
  }
  await run(['set', 'claude', 'claude-cli']); await run(['set', 'role:front', 'claude-cli']); await run(['set', 'role:roleCheck', 'claude-cli']);
  const mis = await run(['set', 'gpt', 'claude-cli', 'gpt-6.1-terra']);
  ok(mis.code === 0 && mis.lines.includes('경고: gpt — gpt-6.1-terra은 claude-cli(Anthropic)의 모델 이름 같지 않음'), 'set with a model of the other company: saved, with a warning', mis.lines.join(' | '));
  await run(['set', 'gpt', 'codex-cli']);
  const before = fs.readFileSync(cfgFile, 'utf8');
  const bad = await run(['set', 'gpt', 'codex-cli', 'gpt-6.1-terra', 'max']);
  ok(bad.code === 1 && /codex-cli에 없는 강도 "max"/.test(bad.lines.join()) && fs.readFileSync(cfgFile, 'utf8') === before, 'set with an effort the way lacks: refused, file unchanged', bad.lines.join());
  ok((await run(['set', 'bob', 'codex-cli'])).code === 1 && (await run(['set'])).code === 1, 'set an unknown member / without arguments: refused');
  fs.writeFileSync(cfgFile, JSON.stringify({ agents: {} }));
  ok(/setup\.cmd migrate/.test((await run(['set', 'gpt', 'codex-cli'])).lines.join()), 'set on an old config: says migrate');
}

// ---------------------------------------------------------------- migrate
{
  const today = { agents: { claude: { model: 'claude-sonnet-5-5', effort: 'low' }, gpt: { model: 'gpt-6.1-terra', effort: 'low' }, gemini: { model: 'gemini-4-hydrogen' }, grok: { model: 'grok-4.7', effort: 'low' } },
    seats: { gemini: { via: 'gpt', model: 'gpt-6.1-terra', effort: 'low' }, grok: { via: 'gpt', model: 'gpt-6.1-terra', effort: 'low' } } };
  ok(same(migrated(today).cfg.characters, defaults().characters), 'the running config of today (agents + seats) → characters = the defaults');
  const m = migrated({ agents: { claude: { model: 'claude-opus-5-5', effort: 'high' }, gemini: { model: 'gemini-x' } }, seats: { grok: { via: 'claude', model: 'claude-haiku-5-5', effort: 'low' } }, bins: { codex: 'C:/x' }, roleCheck: { on: true, model: 'claude-sonnet-5-5', effort: 'medium', timeoutSec: 12 }, memTime: true });
  ok(same(m.cfg.characters, { claude: { way: 'claude-cli', model: 'claude-opus-5-5', effort: 'high' }, grok: { way: 'claude-cli', model: 'claude-haiku-5-5', effort: 'low' } }), 'agents with a CLI → that way; a seat via claude → claude-cli; gemini (agy) left to the default', JSON.stringify(m.cfg.characters));
  ok(same(m.cfg.roles, { roleCheck: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'medium' } }) && same(m.cfg.roleCheck, { on: true, timeoutSec: 12 }) && m.cfg.memTime === true && !('bins' in m.cfg) && !('seats' in m.cfg), 'roleCheck model/effort → roles; on/timeoutSec stay; other keys kept; bins and seats gone');
  ok(m.notes.some((n) => /^gemini/.test(n)) && m.notes.some((n) => /^bins/.test(n)), 'notes for what could not move');
  const old = path.join(T, 'old-config.json'); fs.writeFileSync(old, JSON.stringify(today));
  fs.writeFileSync(cfgFile, JSON.stringify({ x: 1 }));
  ok((await run(['migrate', '--from', old])).code === 1, 'migrate onto a config that is not empty: refused without --force');
  const r = await run(['migrate', '--from', old, '--force']);
  ok(r.code === 0 && same(cfg().characters, defaults().characters) && !('agents' in cfg()), 'migrate --force: written in the new form', r.lines.join(' | '));
  ok((await run(['migrate', '--from', path.join(T, 'none.json')])).code === 1, 'migrate without the old file: refused');
}

// ---------------------------------------------------------------- status
{
  fs.writeFileSync(cfgFile, '{}');
  const TOKEN = 'sk-ant-oat01-FAKEstatus_token_0123456789abcdef', OKEY = 'sk-proj-FAKEstatus_key_00000000000000000';
  const empty = await run(['status']);
  ok(empty.code === 1 && empty.lines.some((l) => /^ {2}claude-cli: 실행 파일 2\.1\.335\(확인된 판\), 토큰 없음, not logged in: claude 토큰 없음/.test(l)), 'status without a token: binary at the tested version, "토큰 없음", not ready', empty.lines.join(' | '));
  await putSecret(T, 'claude_token', TOKEN, { saved: '2026-12-04' });
  await putSecret(T, 'openai_key', OKEY, { saved: '2026-12-01' });
  fs.writeFileSync(path.join(T, 'verified-versions.json'), JSON.stringify({ 'claude-cli': '2.1.335', 'codex-cli': '0.167.0-alpha.4.1', date: '2026-12-04' }));
  const r = await run(['status'], { now: () => new Date('2026-12-05T00:00:00') });
  const text = r.lines.join('\n');
  ok(r.code === 0 && text.includes('claude-cli: 실행 파일 2.1.335(확인된 판), 토큰 있음(받은 날 2026-12-04, 만료 예상 2027-12-04), 로그인 확인됨'), 'status: claude-cli line as INSTALL.md expects', text);
  ok(text.includes('codex-cli: 실행 파일 0.167.0-alpha.4.1(확인된 판), ChatGPT 로그인') && /openai-api: SDK \S+, 키 있음\(받은 날 2026-12-01\)/.test(text) && text.includes('anthropic-api: SDK') && text.includes('celeris: 키 없음'), 'status: codex login, SDK versions, keys there or not');
  ok(text.includes('순정 확인: 2026-12-04 (claude-cli 2.1.335, codex-cli 0.167.0-alpha.4.1)') && text.includes('모든 연결 준비됨'), 'status: the last verify, all ready');
  ok(!text.includes(TOKEN) && !text.includes(OKEY), 'status: no secret value');
  const late = await run(['status'], { now: () => new Date('2027-11-20T00:00:00') });
  ok(late.lines.some((l) => /만료가 30일 안: setup\.cmd login claude/.test(l)), 'status: a token near its expected end is flagged');
  fs.writeFileSync(path.join(T, 'verified-versions.json'), JSON.stringify({ 'claude-cli': '2.1.300', 'codex-cli': '0.167.0-alpha.4.1', date: '2026-11-01' }));
  const old = await run(['status']);
  ok(old.lines.some((l) => /^순정 확인: 2026-11-01 .* — 지금 깔린 판과 다름\(claude-cli\): setup\.cmd verify --yes$/.test(l)), 'status: a verify of another version than the installed one is flagged');
  fs.writeFileSync(cfgFile, JSON.stringify({ characters: { gpt: { way: 'claude-cli', model: 'gpt-6.1-terra' } } }));
  const st = await run(['status']);
  ok(st.code === 1 && st.lines.includes('경고: gpt — gpt-6.1-terra은 claude-cli(Anthropic)의 모델 이름 같지 않음') && st.lines.at(-1) === '연결은 준비됨, 모델 확인 필요(위 경고)', 'status with a model of the other company: the warning instead of "모든 연결 준비됨", exit 1', st.lines.slice(-3).join(' | '));
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `SETUP CONFIG: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
