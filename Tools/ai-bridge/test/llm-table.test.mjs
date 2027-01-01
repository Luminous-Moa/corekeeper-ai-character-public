// llm/table.mjs and llm/defaults.json: the defaults are today's running values for every character and role, a user
// config replaces fields of one character or role and keeps the rest, wrong ways / models / per-way efforts / names /
// fields are refused with one line, where the config
// is read from (AI_BRIDGE_CONFIG, else the bridge home), which entry a call tag uses.
// Run: node test/llm-table.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { defaults, makeTable, configPath, readConfig, entryOf, cliName, waysOf, upperStrategyEntry, upperStrategyEntryProblem, upperStrategyEntries, upperStrategyWays, wayDefault, modelWarning, entryProblem, WAYS, DECISION_WAYS, EFFORTS } from '../llm/table.mjs';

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
    front: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'low' },
    roleCheck: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'low' },
    exploreDir: { way: 'claude-cli', model: 'claude-haiku-5-5', effort: 'low' },
    bossTactic: { way: 'claude-cli', model: 'claude-haiku-5-5', effort: 'low' },
    moveTactic: { way: 'claude-cli', model: 'claude-haiku-5-5', effort: 'low' },
    precisionTactic: { way: 'celeris-decision', model: 'celeris-1.1-decision', effort: 'none' },
  },
};
ok(same({ characters: defaults().characters, roles: defaults().roles }, RUNNING), 'defaults.json = the running values');
for (const way of WAYS) {
  ok(/결정모델/.test(entryProblem({ way, ...wayDefault('roles', 'front', way) }, 'precisionTactic')), `precisionTactic rejects ${way}`);
  const model = ['claude-cli', 'anthropic-api'].includes(way) ? 'claude-sonnet-5-5' : way === 'gemini-api' ? 'gemini-4-helium' : 'gpt-6.1-terra';
  const expected = { model, effort: 'low' };
  ok(same(wayDefault('characters', 'gpt', way), expected) && same(wayDefault('roles', 'front', way), expected)
    && same(wayDefault('roles', 'roleCheck', way), expected), `characters and roles on ${way} default to ${model} low`);
}
ok(WAYS.every((w) => !makeTable({ characters: { gpt: { way: w, ...wayDefault('characters', 'gpt', w) } } }).x) && WAYS.every((w) => modelWarning({ way: w, ...wayDefault('characters', 'gpt', w) }) === null), 'every way default passes the checks and has no warning');
ok(/Anthropic/.test(modelWarning({ way: 'claude-cli', model: 'gpt-6.1-terra' })) && /OpenAI/.test(modelWarning({ way: 'openai-api', model: 'claude-opus-5-5' })) && /OpenAI/.test(modelWarning({ way: 'openai-api', model: 'gemini-4-helium' })) && /Google/.test(modelWarning({ way: 'gemini-api', model: 'gpt-6.1-terra' })) && modelWarning({ way: 'gemini-api', model: 'gemini-4-helium' }) === null && modelWarning({ way: 'codex-cli', model: 'gpt-6.1-terra' }) === null, 'modelWarning: a model of another company is flagged (not refused)');
ok(!makeTable({ characters: { gpt: { way: 'claude-cli' } } }).characters.gpt.model.startsWith('claude'), 'makeTable itself still keeps fields left out (set is what fills the way default)');
ok(same(makeTable({}), RUNNING) && same(makeTable(), RUNNING), 'no user config: the table is the defaults');
const d = defaults(); d.characters.gpt.model = 'changed';
ok(defaults().characters.gpt.model === 'gpt-6.1-terra', 'defaults() is a fresh copy each time');

// ---------------------------------------------------------------- overlay by character / role
{
  const t = makeTable({ characters: { gpt: { model: 'gpt-6.2' }, grok: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'max' } }, roles: { front: { way: 'anthropic-api' } }, port: 1 });
  ok(same(t.characters.gpt, { way: 'codex-cli', model: 'gpt-6.2', effort: 'low' }), 'one field of a character replaced, the others kept');
  ok(same(t.characters.grok, { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'max' }) && same(t.characters.claude, RUNNING.characters.claude) && same(t.characters.gemini, RUNNING.characters.gemini), 'a whole character replaced; the characters not named stay');
  ok(same(t.roles.front, { way: 'anthropic-api', model: 'claude-sonnet-5-5', effort: 'low' }) && same(t.roles.roleCheck, RUNNING.roles.roleCheck), 'a role\'s way replaced, its model and effort kept');
  ok(same(waysOf(t).sort(), ['anthropic-api', 'celeris-decision', 'claude-cli', 'codex-cli']), 'waysOf: each way the table uses once');
  ok(same(upperStrategyWays({ upperStrategy: { on: false, byMember: { gemini: { way: 'gemini-api' } } } }, t), [])
    && same(upperStrategyWays({ upperStrategy: false }, t), [])
    && same(upperStrategyWays({}, t).sort(), ['claude-cli', 'codex-cli'])
    && same(upperStrategyWays({ upperStrategy: { on: true, byMember: { gemini: { way: 'gemini-api' } } } }, t).sort(), ['claude-cli', 'codex-cli', 'gemini-api'])
    && same(upperStrategyWays({ upperStrategy: { on: true, byMember: { gemini: { way: 'gemini-api' } } } }, t, { stratOn: false }), [])
    && same(upperStrategyWays({ upperStrategy: { on: true, members: ['claude'], byMember: { gemini: { way: 'gemini-api' } } } }, t), ['claude-cli'])
    && same(upperStrategyWays({ upperStrategy: { on: true, members: ['unknown_member'], way: 'gemini-api' } }, t), [])
    && same(upperStrategyWays({ upperStrategy: { on: false, way: 'gemini-api' } }, t, { stratOn: true }), ['gemini-api']),
    'upperStrategyWays: enabled by default when omitted, disabled on false/{on:false}, respects stratOn override, and filters unknown members');
  {
    const t4 = makeTable({ characters: { gemini: { way: 'gemini-api', model: 'gemini-4-helium', effort: 'low' } } });
    const cfgStrat = {
      upperStrategy: {
        on: true,
        way: 'codex-cli',
        model: 'gpt-6.2-sol',
        effort: 'high',
        claudeModel: 'claude-opus-5-6',
        geminiEffort: 'low',
        byMember: {
          claude: { way: 'claude-cli' },
          gemini: { way: 'gemini-api' },
          grok: { way: 'openai-api', model: 'gpt-6.2-custom', effort: 'medium' },
        },
      },
    };
    const entries = upperStrategyEntries(cfgStrat, t4);
    ok(same(upperStrategyEntry('claude', cfgStrat, t4), { way: 'claude-cli', model: 'claude-opus-5-6', effort: 'high' })
      && same(upperStrategyEntry('gpt', cfgStrat, t4), { way: 'codex-cli', model: 'gpt-6.2-sol', effort: 'high' })
      && same(upperStrategyEntry('gemini', cfgStrat, t4), { way: 'gemini-api', model: 'gemini-4-neon', effort: 'low' })
      && same(upperStrategyEntry('grok', cfgStrat, t4), { way: 'openai-api', model: 'gpt-6.2-custom', effort: 'medium' })
      && same(Object.keys(entries), ['claude', 'gpt', 'gemini', 'grok'])
      && same(upperStrategyEntries({ upperStrategy: { on: false } }, t4), {})
      && same(Object.keys(upperStrategyEntries({ upperStrategy: { on: false, members: ['claude', 'gemini'] } }, t4, { stratOn: true })), ['claude', 'gemini'])
      && upperStrategyEntryProblem(entries.gemini) === null
      && /effort: gemini-api에 없는 강도 "max"/.test(upperStrategyEntryProblem({ way: 'gemini-api', model: 'gemini-4-neon', effort: 'max' }) || ''),
      'upperStrategyEntry, upperStrategyEntryProblem & upperStrategyEntries: resolve per-member way/model/effort, validate problems, and honor stratOn');
  }
  ok(same(makeTable({ characters: { gpt: { way: 'openai-api', effort: 'none' } } }).characters.gpt, { way: 'openai-api', model: 'gpt-6.1-terra', effort: 'none' }), 'openai-api takes effort none');
  ok(same(makeTable({ characters: { gemini: { way: 'gemini-api', model: 'gemini-4-helium', effort: 'minimal' } } }).characters.gemini, { way: 'gemini-api', model: 'gemini-4-helium', effort: 'minimal' }), 'gemini-api takes effort minimal');
}

// ---------------------------------------------------------------- refusals
const bad = [
  ['a way that is not one of the four', { characters: { gpt: { way: 'gemini-cli' } } }, /characters\.gpt\.way: 모르는 방식/],
  ['codex-cli with effort max', { characters: { gpt: { effort: 'max' } } }, /characters\.gpt\.effort: codex-cli에 없는 강도 "max"/],
  ['claude-cli with effort none', { characters: { claude: { effort: 'none' } } }, /claude-cli에 없는 강도 "none"/],
  ['anthropic-api with effort minimal', { roles: { front: { way: 'anthropic-api', effort: 'minimal' } } }, /roles\.front\.effort/],
  ['a way change that leaves a default effort the new way lacks', { roles: { front: { way: 'openai-api', effort: 'max' } } }, /openai-api에 없는 강도/],
  ['gemini-api with effort none', { characters: { gemini: { way: 'gemini-api', model: 'gemini-4-helium', effort: 'none' } } }, /gemini-api에 없는 강도 "none"/],
  ['gemini-api with effort max', { characters: { gemini: { way: 'gemini-api', model: 'gemini-4-helium', effort: 'max' } } }, /gemini-api에 없는 강도 "max"/],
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
ok(same(Object.keys(EFFORTS).sort(), [...WAYS, ...DECISION_WAYS].sort()), 'an effort list for each way');
{ // the decision models: only for the roles whose question is a choice
  const entries = DECISION_WAYS.map((way) => ({ way, ...wayDefault('roles', 'exploreDir', way) }));
  ok(same(entries, [
    { way: 'gemini-decision', model: 'gemini-decision-1', effort: 'none' },
    { way: 'liquid-decision', model: 'd1.3-ultra', effort: 'none' },
    { way: 'celeris-decision', model: 'celeris-1.1-decision', effort: 'none' },
  ])
    && entries.every((e) => same(makeTable({ roles: { exploreDir: e } }).roles.exploreDir, e)
      && same(makeTable({ roles: { bossTactic: e } }).roles.bossTactic, e)
      && same(makeTable({ roles: { precisionTactic: e } }).roles.precisionTactic, e)
      && same(makeTable({ roles: { moveTactic: e } }).roles.moveTactic, e)
      && entryProblem(e, 'exploreDir') === null && entryProblem(e, 'bossTactic') === null && entryProblem(e, 'moveTactic') === null && modelWarning(e) === null),
    'decision models: taken by the roles exploreDir, bossTactic and moveTactic with their defaults');
  ok(entries.every((e) => [throws(() => makeTable({ roles: { front: e } })), throws(() => makeTable({ characters: { claude: e } })), entryProblem(e), entryProblem(e, 'front'), upperStrategyEntryProblem(e)].every((m) => /role:exploreDir·role:bossTactic·role:moveTactic·role:precisionTactic에서만/.test(m || '')))
    && /강도 "low"/.test(entryProblem({ ...entries[0], effort: 'low' }, 'exploreDir'))
    && /강도 "low"/.test(entryProblem({ ...entries[0], effort: 'low' }, 'bossTactic'))
    && /강도 "low"/.test(entryProblem({ ...entries[0], effort: 'low' }, 'moveTactic')), 'decision models: refused for every other role, a character and the deep thought; effort none only');
}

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
  ok(cliName('claude-cli') === 'claude' && cliName('codex-cli') === 'codex' && cliName('anthropic-api') === 'anthropic-api' && cliName('openai-api') === 'openai-api' && cliName('gemini-api') === 'gemini-api', 'cliName: the short names of the records');
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `LLM TABLE: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
