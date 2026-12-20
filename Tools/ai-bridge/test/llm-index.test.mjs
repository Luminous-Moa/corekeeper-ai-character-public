// llm/index.mjs with stand-in CLIs (test/fake-cli) in a temporary AI_BRIDGE_HOME (no real CLI, no model): the result
// in the contract's shape, every call in a folder of its own that is gone afterwards, calls with the same tag (role:front
// three at once; a codex member three at once) each getting their own brief and keeping their own answer file to the
// end, a plan call and a judge call of one member side by side, cancel(tag) ending exactly that tag (gemini not gpt,
// claude not judge:claude), limits that are not positive start nothing, secrets masked, status / check / versions.
// Run: node test/llm-index.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { createLlm, safeTag } from '../llm/index.mjs';
import { makeTable } from '../llm/table.mjs';
import { loadSdk } from '../llm/api-common.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'llm-index-test-'));
// the temporary folder goes even when the run stops early (a failed check that throws, Ctrl+C)
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
process.once('SIGINT', () => process.exit(130));
process.env.AI_BRIDGE_HOME = T;
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const sha = (s) => crypto.createHash('sha256').update(s, 'utf8').digest('hex');
const bins = { claude: [process.execPath, path.join(HERE, 'fake-cli', 'claude.mjs')], codex: [process.execPath, path.join(HERE, 'fake-cli', 'codex.mjs')] };
const TOKEN = 'sk-ant-oat01-FAKEindex_test_token_0123456789abcdef';
const table = makeTable({});
const llm = createLlm({ table, secrets: { claude_token: { value: TOKEN, saved: '2026-12-04' } }, home: T, bins });
const work = () => { const w = path.join(T, 'work'); return fs.existsSync(w) ? fs.readdirSync(w).flatMap((t) => fs.readdirSync(path.join(w, t)).map((d) => `${t}/${d}`)) : []; };
const C = (tag, o = {}) => llm.call({ tag, ...table.characters[tag.replace(/^judge:/, '')], system: `brief of ${tag} ${o.n ?? ''}`, turn: 'turn', timeoutMs: 15000, ...o });
const R = (tag, o = {}) => llm.call({ tag, ...table.roles[tag.slice(5)], system: `brief of ${tag} ${o.n ?? ''}`, turn: 'turn', timeoutMs: 15000, ...o });
const got = (r) => { try { return JSON.parse(r.text); } catch { return {}; } };

// ---------------------------------------------------------------- one call, the contract
{
  const r = await R('role:front');
  ok(JSON.stringify(Object.keys(r)) === JSON.stringify(['ok', 'text', 'ms', 'model', 'effort', 'way', 'usage', 'error', 'detail', 'detail_raw']), 'result keys in the contract\'s order', Object.keys(r).join(','));
  ok(r.ok && r.way === 'claude-cli' && r.model === 'claude-sonnet-5-5' && r.effort === 'low' && r.error === null && typeof r.ms === 'number' && r.usage?.cache_write === 25824, 'role:front: ok with the table\'s way / model / effort and usage', r.detail);
  const g = got(r);
  ok(path.dirname(g.cwd) === path.join(T, 'work', 'role-front') && safeTag('judge:claude') === 'judge-claude', 'the call ran in <home>\\work\\role-front\\<id> (no colon in a folder name)', g.cwd);
  ok(!fs.existsSync(g.cwd) && work().length === 0, 'its folder is gone after the call');
}

// ---------------------------------------------------------------- same tag at once, plan + judge of one member
{
  const fronts = await Promise.all([300, 900, 100].map((ms, n) => R('role:front', { n, turn: `MODE:sleep${ms}\n` })));
  const gs = fronts.map(got);
  ok(fronts.every((r) => r.ok) && gs.every((g, n) => g.sys === sha(`brief of role:front ${n}`)), 'role:front three at once: each child read its own brief');
  ok(new Set(gs.map((g) => g.cwd)).size === 3, 'role:front three at once: three folders');
  const gpts = await Promise.all([200, 1200, 600].map((ms, n) => C('gpt', { n, turn: `MODE:sleep${ms}\n` })));
  const hs = gpts.map(got);
  ok(gpts.every((r) => r.ok) && hs.every((h, n) => h.keptToEnd === true && h.stdin === sha(`brief of gpt ${n}\n\n=====\n\nMODE:sleep${[200, 1200, 600][n]}\n`)), 'gpt three at once: own stdin, own answer file kept to the end though others ended first');
  const [plan, judge] = await Promise.all([C('claude', { n: 'p', turn: 'MODE:sleep500\n' }), C('judge:claude', { n: 'j', turn: 'MODE:sleep200\n', effort: 'high' })]);
  ok(plan.ok && judge.ok && got(plan).sys === sha('brief of claude p') && got(judge).sys === sha('brief of judge:claude j'), 'claude plan + judge:claude at once: each its own brief');
  ok(judge.effort === 'high' && got(judge).argv.includes('high') && path.basename(path.dirname(got(judge).cwd)) === 'judge-claude', 'the judge call\'s own effort reached the CLI; its folder under judge-claude');
  const longSys = 'S'.repeat(4500);
  const judgeGpt = await C('judge:gpt', { system: longSys, turn: 'turn_j', turnPrefix: 'PREFIX_J', cacheKeyHint: 'mh1', noSeed: true });
  const judgeClaudePref = await C('judge:claude', { system: 'SYS_J', turn: 'turn_c', turnPrefix: 'PREFIX_C', cacheKeyHint: 'mh2', noSeed: true });
  ok(judgeGpt.ok && got(judgeGpt).isFork === false && got(judgeGpt).stdin === sha(`${longSys}\n\n=====\n\nPREFIX_J\n\nturn_j`)
    && judgeClaudePref.ok && got(judgeClaudePref).sys === sha('SYS_J\n\nPREFIX_C') && got(judgeClaudePref).turn === sha('turn_c'),
    'llm/index: forwards turnPrefix, cacheKeyHint, and noSeed:true (codex judge skips seeding even on long system)');
  const badPref = await llm.call({ tag: 'judge:claude', ...table.characters.claude, system: 's', turn: 't', turnPrefix: 123, timeoutMs: 1000 });
  const badHint = await llm.call({ tag: 'judge:claude', ...table.characters.claude, system: 's', turn: 't', cacheKeyHint: 123, timeoutMs: 1000 });
  ok(!badPref.ok && badPref.error === 'spawn' && !badHint.ok && badHint.error === 'spawn', 'llm/index: rejects non-string turnPrefix / cacheKeyHint before spawning');
  ok(work().length === 0, 'all folders gone');
}

// ---------------------------------------------------------------- cancel(tag)
{
  const g = C('gpt', { turn: 'MODE:sleep1500\n' }), m = C('gemini', { turn: 'MODE:sleep60000\n' });
  await new Promise((res) => setTimeout(res, 400));
  const n = llm.cancel('gemini');
  const [rg, rm] = await Promise.all([g, m]);
  ok(n === 1 && rm.error === 'aborted' && rg.ok, 'cancel(gemini) ends gemini\'s codex call, not gpt\'s on the same codex', `${n} ${rm.error} ${rg.error}`);
  const p = C('claude', { turn: 'MODE:sleep60000\n' }), j = C('judge:claude', { turn: 'MODE:sleep1500\n' });
  await new Promise((res) => setTimeout(res, 400));
  const k = llm.cancel('claude');
  const [rp, rj] = await Promise.all([p, j]);
  ok(k === 1 && rp.error === 'aborted' && rj.ok, 'cancel(claude) (a plan cut off) ends the plan call, not judge:claude', `${k} ${rp.error} ${rj.error}`);
  ok(llm.cancel('grok') === 0 && llm.cancel('claude') === 0, 'cancel with nothing running under the tag: 0');
  const ac = new AbortController(); const q = C('grok', { turn: 'MODE:sleep60000\n', signal: ac.signal });
  setTimeout(() => ac.abort(), 300);
  ok((await q).error === 'aborted', 'the caller\'s own signal also ends the call');
  ok(work().length === 0, 'cancelled calls\' folders gone too');
}

// ---------------------------------------------------------------- refused before anything starts
{
  const before = fs.readdirSync(T).length;
  for (const [what, o] of [['NaN', { timeoutMs: NaN }], ['0', { timeoutMs: 0 }], ['no tag', { tag: '' }], ['a way not in the four', { way: 'gemini-cli' }], ['turn not a string', { turn: null }],
    ['no model (an empty override)', { model: undefined }], ['a model that reads as a flag', { model: '--help' }],
    ['effort max on codex (a judge override outside the way list)', { effort: 'max' }], ['effort with a quote', { effort: 'low"x' }]]) {
    const r = await llm.call({ tag: 'gpt', ...table.characters.gpt, system: 's', turn: 't', timeoutMs: 1000, ...o });
    ok(!r.ok && r.error === 'spawn' && /^spawn: /.test(r.detail), `${what}: spawn before any child`, r.detail);
  }
  ok(work().length === 0 && fs.readdirSync(T).length === before, 'no folder made for them');
}

// ---------------------------------------------------------------- secrets masked, status, check, versions
{
  const r = await C('claude', { turn: 'MODE:leak\n' });
  ok(!r.ok && r.detail_raw.includes('[redacted]') && !JSON.stringify(r).includes(TOKEN), 'a CLI text holding the token: masked in the result');
  ok(llm.status('role:front').ready && llm.status('gpt').ready && llm.status('judge:grok').way === 'codex-cli', 'status before check: binaries and token there → ready');
  const noTok = createLlm({ table, secrets: {}, home: T, bins: { claude: bins.claude, codex: path.join(T, 'none.exe') } });
  ok(/claude 토큰 없음/.test(noTok.status('claude').detail) && /codex 실행 파일 없음/.test(noTok.status('gpt').detail) && !noTok.status('x').ready, 'status: no token, no codex binary, unknown tag');
  ok(noTok.status('claude').error === 'login' && noTok.status('gpt').error === 'spawn' && noTok.status('x').error === 'spawn' && llm.status('gpt').error === null, 'status error: login / spawn / spawn for an unknown tag / null when ready');
  const api = createLlm({ table: makeTable({ characters: { gpt: { way: 'openai-api' } } }), secrets: {}, home: T, bins });
  ok(/OpenAI API 키 없음/.test(api.status('gpt').detail) && (await api.call({ tag: 'gpt', way: 'openai-api', model: 'm', effort: 'low', system: 's', turn: 't', timeoutMs: 1000 })).error === ((await loadSdk('openai')) ? 'login' : 'spawn'), 'an API way without its key: not ready; a call fails before any request');
  const emptySetup = path.join(T, 'no-sdk'); fs.mkdirSync(emptySetup);
  const apiTable = makeTable({ characters: { claude: { way: 'anthropic-api' }, gpt: { way: 'openai-api' } } });
  const apiNoSdk = createLlm({ table: apiTable, secrets: { anthropic_key: { value: 'sk-ant-api03-FAKEkey1234567890' }, openai_key: { value: 'sk-proj-FAKEkey12345678901234567890' } }, home: T, cliDir: emptySetup, bins });
  const cNoSdk = await apiNoSdk.check();
  ok(cNoSdk['anthropic-api'].error === 'spawn' && apiNoSdk.status('claude').error === 'spawn' && cNoSdk['openai-api'].error === 'spawn' && apiNoSdk.status('gpt').error === 'spawn', 'check() & status() on missing API SDK: error spawn', JSON.stringify(cNoSdk));
  {
    const oldA = process.env.ANTHROPIC_CUSTOM_HEADERS, oldO = process.env.OPENAI_CUSTOM_HEADERS;
    process.env.ANTHROPIC_CUSTOM_HEADERS = 'Authorization: Bearer bad'; process.env.OPENAI_CUSTOM_HEADERS = 'openai-organization: bad';
    try {
      const apiClash = createLlm({ table: apiTable, secrets: { anthropic_key: { value: 'sk-ant-api03-FAKEkey1234567890' }, openai_key: { value: 'sk-proj-FAKEkey12345678901234567890' } }, home: T, bins });
      const cClash = await apiClash.check();
      ok(cClash['anthropic-api'].error === 'spawn' && apiClash.status('claude').error === 'spawn' && cClash['openai-api'].error === 'spawn' && apiClash.status('gpt').error === 'spawn', 'check() & status() on SDK custom header clash: error spawn', JSON.stringify(cClash));
    } finally {
      if (oldA === undefined) delete process.env.ANTHROPIC_CUSTOM_HEADERS; else process.env.ANTHROPIC_CUSTOM_HEADERS = oldA;
      if (oldO === undefined) delete process.env.OPENAI_CUSTOM_HEADERS; else process.env.OPENAI_CUSTOM_HEADERS = oldO;
    }
  }
  const lines = [];
  const l2 = createLlm({ table, secrets: { claude_token: { value: TOKEN } }, home: T, bins, log: (o) => lines.push(o) });
  const stale = path.join(T, 'work', 'gpt', 'left-behind'); fs.mkdirSync(stale, { recursive: true });
  const oldSeedDir = path.join(T, 'codex-home', 'sessions', '2025', '01', '01');
  fs.mkdirSync(oldSeedDir, { recursive: true });
  const oldSeed = path.join(oldSeedDir, 'rollout-2025-01-01-old.jsonl');
  fs.writeFileSync(oldSeed, '{"type":"session_meta"}\n');
  const oldTime = new Date(Date.now() - 48 * 3600 * 1000);
  fs.utimesSync(oldSeed, oldTime, oldTime);
  const c = await l2.check();
  ok(lines.some((o) => o.event === 'work_left' && o.calls === 1) && fs.existsSync(stale), 'check: a call folder left behind is counted and logged, not removed');
  ok(!lines.some((o) => o.event === 'codex_seeds_pruned') && fs.existsSync(oldSeed), 'check: read-only check does NOT prune codex seed sessions (protects running bridge from setup.cmd status)');
  const pr1 = l2.pruneSeeds();
  ok(pr1.removed === 1 && pr1.dirsRemoved === 3 && !fs.existsSync(oldSeed) && lines.some((o) => o.event === 'codex_seeds_pruned' && o.removed === 1 && o.dirsRemoved === 3), 'pruneSeeds: bridge-startup pruning removes old codex seed sessions and logs codex_seeds_pruned', JSON.stringify(pr1));
  const emptyDateOnly = path.join(T, 'codex-home', 'sessions', '2024', '02', '03');
  fs.mkdirSync(emptyDateOnly, { recursive: true });
  const linesBeforeEmpty = lines.length;
  const prDirs = l2.pruneSeeds();
  ok(prDirs.removed === 0 && prDirs.dirsRemoved === 3 && lines.slice(linesBeforeEmpty).some((o) => o.event === 'codex_seeds_pruned' && o.dirsRemoved === 3), 'pruneSeeds: logs codex_seeds_pruned when empty date dirs alone are removed', JSON.stringify(prDirs));
  fs.rmSync(path.join(T, 'work'), { recursive: true, force: true });
  ok(c['claude-cli'].ok && c['codex-cli'].ok && Object.keys(c).length === 2, 'check: auth status / login status of the two ways the table uses', JSON.stringify(c));
  ok(lines.some((o) => o.event === 'codex_helpers' && o.noLock === 0), 'check: the codex helper folders counted and logged');
  fs.writeFileSync(path.join(T, 'fake-login.txt'), 'apikey');
  const c2 = await l2.check();
  ok(c2['codex-cli'].error === 'auth' && !l2.status('gpt').ready && l2.status('claude').ready, 'after a check, status reads its result (codex API-key login → not ready)');
  ok(l2.status('gpt').error === 'auth' && l2.status('claude').error === null, 'after a check, status error is the word check found (auth)');
  const v = await llm.versions();
  ok(v['claude-cli'] === '2.1.335' && v['codex-cli'] === '0.167.0-alpha.4.1' && 'openai' in v && '@anthropic-ai/sdk' in v, 'versions: both CLIs and the SDKs', JSON.stringify(v));

  // partial check([way]) and preflight transient timeout recovery (cooldown after completion + concurrent coalescing)
  const linesBeforePartial = lines.length;
  const partialSeedDir = path.join(T, 'codex-home', 'sessions', '2025', '01', '02');
  fs.mkdirSync(partialSeedDir, { recursive: true });
  const partialSeed = path.join(partialSeedDir, 'rollout-2025-01-02-old.jsonl');
  fs.writeFileSync(partialSeed, '{"type":"session_meta"}\n');
  fs.utimesSync(partialSeed, oldTime, oldTime);
  const onlyC = await l2.check(['claude-cli']);
  const onlyX = await l2.check(['codex-cli']);
  ok(Object.keys(onlyC).join(',') === 'claude-cli' && onlyC['claude-cli'].ok && Object.keys(onlyX).join(',') === 'codex-cli'
    && !lines.slice(linesBeforePartial).some((o) => o.event === 'codex_helpers' || o.event === 'codex_seeds_pruned') && fs.existsSync(partialSeed),
    'check([way]): rechecks only the requested way without overwriting others or repeating startup helper/seed pruning', JSON.stringify({ onlyC, onlyX }));
  const { createPreflight } = await import('../preflight.mjs');
  let calls = 0, claudeSt = { way: 'claude-cli', model: 'm', effort: 'low', ready: false, error: 'timeout', detail: 'timeout: slow' };
  const fakeLlm = {
    status: (id) => (id === 'claude' ? claudeSt : { way: 'codex-cli', model: 'm', effort: 'low', ready: false, error: 'login', detail: 'not logged in' }),
    check: async (ws) => {
      calls++;
      await new Promise((r) => setTimeout(r, 80));
      if (calls >= 2 && ws?.includes('claude-cli')) claudeSt = { way: 'claude-cli', model: 'm', effort: 'low', ready: true, error: null, detail: '' };
    },
  };
  const sw = new Map([['gear_facts', 'body.gear_facts v 99 (reads v 1): gear values not known']]);
  const pf = createPreflight({ MEMBERS: { claude: { cli: 'claude' }, gpt: { cli: 'codex' } }, llm: fakeLlm, sideWarnings: sw, retryMs: 60 });
  pf.markChecked();
  const hBefore = pf.health();
  const mGpt = await pf.check('gpt');   // permanent login error: must not recheck
  const callsAfterGpt = calls;
  // two concurrent checks coalesce into one; check takes 80ms (> retryMs 60ms) and stays timeout, so cooldown must still block immediate next call!
  const [mC1a, mC1b] = await Promise.all([pf.check('claude'), pf.check('claude')]);
  const callsAfterBurst = calls;
  const mCooldown = await pf.check('claude');   // immediately after completion: blocked by retryMs cooldown
  const callsDuringCooldown = calls;
  await new Promise((r) => setTimeout(r, 80));
  const mHealed = await pf.check('claude');     // after cooldown: retries once and heals
  ok(callsAfterGpt === 0 && !mGpt.ok && callsAfterBurst === 1 && !mC1a.ok && !mC1b.ok && callsDuringCooldown === 1 && !mCooldown.ok && calls === 2 && mHealed.ok && hBefore.side_warnings?.[0]?.includes('v 99'),
    'preflight: coalesces concurrent retries, enforces retryMs after completion even when check > retryMs, heals after cooldown, skips permanent login, exposes side_warnings',
    JSON.stringify({ callsAfterGpt, callsAfterBurst, callsDuringCooldown, calls, mHealed: mHealed.ok }));
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `LLM INDEX: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
