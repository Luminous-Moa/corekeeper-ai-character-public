// llm/table.mjs and llm/defaults.json: the defaults are today's running values for every character and role, a user
// config replaces fields of one character or role and keeps the rest, wrong ways / models / per-way efforts / names /
// fields are refused with one line, a config with the old keys (agents, seats, bins) stops the start, where the config
// is read from (AI_BRIDGE_CONFIG, else the bridge home), which entry a call tag uses.
// Run: node test/llm-table.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { defaults, makeTable, configPath, readConfig, entryOf, cliName, waysOf, wayDefault, modelWarning, WAYS, EFFORTS } from '../llm/table.mjs';

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'llm-table-test-'));
// the temporary folder goes even when the run stops early (a failed check that throws, Ctrl+C)
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
process.once('SIGINT', () => process.exit(130));
process.env.AI_BRIDGE_HOME = T;
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const throws = (f) => { try { f(); return null; } catch (e) { return e.message; } };
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);

// ---------------------------------------------------------------- defaults = today's running values
const RUNNING = {
  characters: {
    claude: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'low' },
    gpt: { way: 'codex-cli', model: 'gpt-6.1-terra', effort: 'low' },
    gemini: { way: 'codex-cli', model: 'gpt-6.1-terra', effort: 'low' },
    grok: { way: 'codex-cli', model: 'gpt-6.1-terra', effort: 'low' },
  },
  roles: {
    front: { way: 'claude-cli', model: 'claude-opus-5-5', effort: 'low' },
    roleCheck: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'low' },
  },
};
ok(same({ characters: defaults().characters, roles: defaults().roles }, RUNNING), 'defaults.json = the running values');
ok(same(wayDefault('characters', 'gpt', 'claude-cli'), { model: 'claude-sonnet-5-5', effort: 'low' }) && same(wayDefault('characters', 'claude', 'openai-api'), { model: 'gpt-6.1-terra', effort: 'low' }), 'way defaults: a claude model for the Anthropic ways, a gpt model for the OpenAI ways');
ok(same(wayDefault('roles', 'front', 'anthropic-api'), { model: 'claude-opus-5-5', effort: 'low' }) && same(wayDefault('roles', 'front', 'codex-cli'), { model: 'gpt-6.1-terra', effort: 'low' }) && same(wayDefault('roles', 'roleCheck', 'claude-cli'), { model: 'claude-sonnet-5-5', effort: 'low' }), 'role way defaults: front an Opus on the Anthropic ways, roleCheck a Sonnet');
ok(WAYS.every((w) => !makeTable({ characters: { gpt: { way: w, ...wayDefault('characters', 'gpt', w) } } }).x) && WAYS.every((w) => modelWarning({ way: w, ...wayDefault('characters', 'gpt', w) }) === null), 'every way default passes the checks and has no warning');
ok(/Anthropic/.test(modelWarning({ way: 'claude-cli', model: 'gpt-6.1-terra' })) && /OpenAI/.test(modelWarning({ way: 'openai-api', model: 'claude-opus-5-5' })) && modelWarning({ way: 'codex-cli', model: 'gpt-6.1-terra' }) === null, 'modelWarning: a model of the other company is flagged (not refused)');
ok(!makeTable({ characters: { gpt: { way: 'claude-cli' } } }).characters.gpt.model.startsWith('claude'), 'makeTable itself still keeps fields left out (set is what fills the way default)');
ok(same(makeTable({}), RUNNING) && same(makeTable(), RUNNING), 'no user config: the table is the defaults');
const d = defaults(); d.characters.gpt.model = 'changed';
ok(defaults().characters.gpt.model === 'gpt-6.1-terra', 'defaults() is a fresh copy each time');

// ---------------------------------------------------------------- overlay by character / role
{
  const t = makeTable({ characters: { gpt: { model: 'gpt-6.2' }, grok: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'max' } }, roles: { front: { way: 'anthropic-api' } }, port: 1 });
  ok(same(t.characters.gpt, { way: 'codex-cli', model: 'gpt-6.2', effort: 'low' }), 'one field of a character replaced, the others kept');
  ok(same(t.characters.grok, { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'max' }) && same(t.characters.claude, RUNNING.characters.claude) && same(t.characters.gemini, RUNNING.characters.gemini), 'a whole character replaced; the characters not named stay');
  ok(same(t.roles.front, { way: 'anthropic-api', model: 'claude-opus-5-5', effort: 'low' }) && same(t.roles.roleCheck, RUNNING.roles.roleCheck), 'a role\'s way replaced, its model and effort kept');
  ok(same(waysOf(t).sort(), ['anthropic-api', 'claude-cli', 'codex-cli']), 'waysOf: each way the table uses once');
  ok(same(makeTable({ characters: { gpt: { way: 'openai-api', effort: 'none' } } }).characters.gpt, { way: 'openai-api', model: 'gpt-6.1-terra', effort: 'none' }), 'openai-api takes effort none');
}

// ---------------------------------------------------------------- refusals
const bad = [
  ['a way that is not one of the four', { characters: { gpt: { way: 'gemini-cli' } } }, /characters\.gpt\.way: 모르는 방식/],
  ['codex-cli with effort max', { characters: { gpt: { effort: 'max' } } }, /characters\.gpt\.effort: codex-cli에 없는 강도 "max"/],
  ['claude-cli with effort none', { characters: { claude: { effort: 'none' } } }, /claude-cli에 없는 강도 "none"/],
  ['anthropic-api with effort minimal', { roles: { front: { way: 'anthropic-api', effort: 'minimal' } } }, /roles\.front\.effort/],
  ['a way change that leaves a default effort the new way lacks', { roles: { front: { way: 'openai-api', effort: 'max' } } }, /openai-api에 없는 강도/],
  ['an empty model', { characters: { gpt: { model: '' } } }, /model: 모델 이름이 아님/],
  ['a model with a space', { characters: { gpt: { model: 'gpt 6' } } }, /model: 모델 이름이 아님/],
  ['a model starting with "-" (it would read as a flag)', { characters: { claude: { model: '--dangerously' } } }, /model: 모델 이름이 아님/],
  ['a member the mod does not have', { characters: { bob: { model: 'x' } } }, /characters\.bob: 모르는 이름/],
  ['a role that does not exist', { roles: { judge: { model: 'x' } } }, /roles\.judge: 모르는 이름/],
  ['a field that is not way / model / effort', { characters: { gpt: { modle: 'x' } } }, /모르는 칸 modle/],
  ['an entry that is not an object', { characters: { gpt: 'codex-cli' } }, /characters\.gpt: 객체가 아님/],
  ['characters not an object', { characters: [] }, /characters: 객체가 아님/],
];
for (const [what, cfg, re] of bad) { const m = throws(() => makeTable(cfg)); ok(m && re.test(m) && !m.includes('\n'), `refused (one line): ${what}`, m); }
for (const k of ['agents', 'seats', 'bins']) {
  const m = throws(() => makeTable({ [k]: {} }, defaults(), 'C:\\x\\config.json'));
  ok(m && m.includes(`옛 키(${k})`) && m.includes('setup.cmd migrate') && m.includes('C:\\x\\config.json'), `old key ${k}: the start stops with how to move it`, m);
}
ok(/옛 키\(agents, seats\)/.test(throws(() => makeTable({ agents: {}, seats: {}, characters: {} })) || ''), 'old keys named together');
ok(same(Object.keys(EFFORTS).sort(), [...WAYS].sort()), 'an effort list for each of the four ways');

// ---------------------------------------------------------------- where the config is read
{
  ok(configPath({ AI_BRIDGE_CONFIG: 'C:\\c.json', AI_BRIDGE_HOME: T }) === 'C:\\c.json' && configPath({ AI_BRIDGE_HOME: T }) === path.join(T, 'config.json'), 'configPath: AI_BRIDGE_CONFIG, else <home>\\config.json');
  ok(configPath({ LOCALAPPDATA: 'C:\\L' }) === path.join('C:\\L', 'CoreKeeperAIBridge', 'config.json'), 'configPath without either: %LOCALAPPDATA%\\CoreKeeperAIBridge\\config.json');
  ok(same(readConfig({ AI_BRIDGE_HOME: T }), {}), 'no config file: {}');
  fs.writeFileSync(path.join(T, 'config.json'), '\uFEFF{"characters":{"gpt":{"effort":"medium"}},"memTime":true}');
  const cfg = readConfig({ AI_BRIDGE_HOME: T });
  ok(cfg.memTime === true && makeTable(cfg).characters.gpt.effort === 'medium', 'config.json read (BOM allowed) and laid over');
  fs.writeFileSync(path.join(T, 'config.json'), '{ broken');
  ok(/설정 파일을 읽지 못함/.test(throws(() => readConfig({ AI_BRIDGE_HOME: T })) || ''), 'broken JSON: one line naming the file');
  fs.writeFileSync(path.join(T, 'config.json'), '[1]');
  ok(/JSON 객체가 아님/.test(throws(() => readConfig({ AI_BRIDGE_HOME: T })) || ''), 'a JSON array: refused');
}

// ---------------------------------------------------------------- tags
{
  const t = makeTable({ characters: { claude: { effort: 'high' } } });
  ok(entryOf(t, 'claude') === t.characters.claude && entryOf(t, 'judge:claude') === t.characters.claude, 'plan tag and judge:<member> use the character');
  ok(entryOf(t, 'role:front') === t.roles.front && entryOf(t, 'role:roleCheck') === t.roles.roleCheck, 'role:<role> uses the role');
  ok(entryOf(t, 'bob') === null && entryOf(t, 'role:x') === null && entryOf(t, '') === null, 'unknown tags: null');
  ok(cliName('claude-cli') === 'claude' && cliName('codex-cli') === 'codex' && cliName('anthropic-api') === 'anthropic-api' && cliName('openai-api') === 'openai-api', 'cliName: the short names of the records');
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `LLM TABLE: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
