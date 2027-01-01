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
const FAKE_LEAK = 'sk-ant-oat01-FAKEcli_test_token_0123456789abcdefABCDEF';
const table = makeTable({});
const llm = createLlm({ table, secrets: {}, home: T, bins });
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

// ---------------------------------------------------------------- open(): one conversation, a turn at a time
{
  const dir = path.join(T, 'front-work', 'w-claude');
  for (const who of ['claude', 'gpt']) {
    const conv = llm.open({ tag: 'role:front', ...table.characters[who], system: 'S', dir });
    const a = await conv.say('one', { timeoutMs: 15000 }), bad = await conv.say('MODE:limit\n', { timeoutMs: 15000 }), b = await conv.say('two', { timeoutMs: 15000 });
    const args = got(b).argv.join(' ');
    ok(a.ok && !bad.ok && b.ok && a.session_id && !got(a).argv.join(' ').includes('resume') && args.includes('resume') && args.includes(a.session_id) && path.resolve(got(b).cwd) === path.resolve(dir),
      `open (${table.characters[who].way}): the next turn resumes the conversation of the first, in its folder; a failed turn in between does not move it`, args);
  }
  const bodies = [];
  const api = createLlm({ table, secrets: { gemini_key: { value: 'AIzaSyFAKEindex_gemini_key_0123456789abcdef' } }, home: T, cliDir: path.join(T, 'none'),
    apiFetch: async (url, o) => {
      bodies.push(JSON.parse(o.body));
      return bodies.length === 2 ? new Response('{}', { status: 500 })
        : new Response(JSON.stringify({ candidates: [{ finishReason: 'STOP', content: { role: 'model', parts: [{ text: `answer ${bodies.length}`, thoughtSignature: `sig-${bodies.length}` }] } }], usageMetadata: {} }), { status: 200, headers: { 'content-type': 'application/json' } });
    } });
  const conv = api.open({ tag: 'role:front', way: 'gemini-api', model: 'gemini-3.5-pro', effort: 'low', system: 'S', dir });
  const rs = []; for (const t of ['one', 'lost', 'two']) rs.push(await conv.say(t, { timeoutMs: 5000 }));
  ok(rs[0].ok && !rs[1].ok && rs[2].ok && JSON.stringify(bodies[2].contents) === JSON.stringify([{ role: 'user', parts: [{ text: 'one' }] }, { role: 'model', parts: [{ text: 'answer 1', thoughtSignature: 'sig-1' }] }, { role: 'user', parts: [{ text: 'two' }] }]),
    'open (gemini-api): the turns that succeeded are sent again before the new one', JSON.stringify([rs[0].detail, rs[2].detail, bodies[2]?.contents]));
}

// ---------------------------------------------------------------- a decision model: the role's question only, the choices handed on
{
  const entry = { way: 'liquid-decision', model: 'd1.3-ultra', effort: 'none' }, dTable = makeTable({ roles: { exploreDir: entry } }), sent = [];
  const mk = (secrets) => createLlm({ table: dTable, secrets, home: T, bins, apiFetch: async (url, o) => { sent.push({ url, body: JSON.parse(o.body) }); return new Response(JSON.stringify({ answers: { m: { choice: 'c1', probabilities: { c1: 0.5 } } } })); } });
  const d = mk({ liquid_key: { value: 'FAKEindex_liquid_key_0123456789' } }), noKey = mk({});
  const o = { ...entry, system: 'S', turn: 'T', choices: [{ code: 'c1', text: '북' }, { code: 'c2', text: '동' }], timeoutMs: 5000 };
  const r = await d.call({ tag: 'role:exploreDir', ...o });
  ok(r.ok && r.way === 'liquid-decision' && r.text === '{"pick":"c1","why":"확률 0.50"}' && sent.length === 1 && sent[0].body.questions.m.criteria.c2 === '동', 'role:exploreDir calls a decision model with its choices', JSON.stringify(r));
  const refused = await Promise.all(['role:front', 'claude', 'judge:claude', 'strategy:w:claude'].map((tag) => d.call({ tag, ...o })));
  ok(refused.every((x) => x.error === 'spawn' && /role:exploreDir·role:bossTactic·role:moveTactic·role:precisionTactic에서만/.test(x.detail)) && sent.length === 1, 'any other tag: refused before a request', refused[0].detail);
  ok(d.status('role:exploreDir').ready && (await d.check(['liquid-decision']))['liquid-decision'].ok && !noKey.status('role:exploreDir').ready && noKey.wayStatus('liquid-decision').error === 'login'
    && (await noKey.check(['liquid-decision']))['liquid-decision'].error === 'login' && (await noKey.call({ tag: 'role:exploreDir', ...o })).error === 'login' && sent.length === 1, 'without its key: login, by status, check and call');
}

// ---------------------------------------------------------------- secrets masked, status, check, versions
{
  const r = await C('claude', { turn: 'MODE:leak\n' });
  ok(!r.ok && r.detail_raw.includes('[redacted]') && !JSON.stringify(r).includes(FAKE_LEAK), 'a CLI text holding an sk-ant token: masked in the result');
  ok(llm.status('role:front').ready && llm.status('gpt').ready && llm.status('judge:grok').way === 'codex-cli', 'status before check: both CLI binaries there → ready');
  const noBin = createLlm({ table, secrets: {}, home: T, bins: { claude: path.join(T, 'none-c.exe'), codex: path.join(T, 'none-x.exe') } });
  ok(/claude 실행 파일 없음/.test(noBin.status('claude').detail) && /codex 실행 파일 없음/.test(noBin.status('gpt').detail) && !noBin.status('x').ready, 'status: no claude binary, no codex binary, unknown tag');
  ok(noBin.status('claude').error === 'spawn' && noBin.status('gpt').error === 'spawn' && noBin.status('x').error === 'spawn' && llm.status('gpt').error === null, 'status error: spawn / spawn / spawn for an unknown tag / null when ready');
  const api = createLlm({ table: makeTable({ characters: { gpt: { way: 'openai-api' } } }), secrets: {}, home: T, bins });
  ok(/OpenAI API 키 없음/.test(api.status('gpt').detail) && (await api.call({ tag: 'gpt', way: 'openai-api', model: 'm', effort: 'low', system: 's', turn: 't', timeoutMs: 1000 })).error === ((await loadSdk('openai')) ? 'login' : 'spawn'), 'an API way without its key: not ready; a call fails before any request');
  const emptySetup = path.join(T, 'no-sdk'); fs.mkdirSync(emptySetup);
  const apiTable = makeTable({ characters: { claude: { way: 'anthropic-api' }, gpt: { way: 'openai-api' } } });
  const apiNoSdk = createLlm({ table: apiTable, secrets: { anthropic_key: { value: 'sk-ant-api03-FAKEkey1234567890' }, openai_key: { value: 'sk-proj-FAKEkey12345678901234567890' } }, home: T, cliDir: emptySetup, bins });
  const cNoSdk = await apiNoSdk.check();
  ok(cNoSdk['anthropic-api'].error === 'spawn' && apiNoSdk.status('claude').error === 'spawn' && cNoSdk['openai-api'].error === 'spawn' && apiNoSdk.status('gpt').error === 'spawn', 'check() & status() on missing API SDK: error spawn', JSON.stringify(cNoSdk));
  // gemini-api uses built-in fetch (no external SDK required) and works even when setup folder is empty
  const gemTable = makeTable({ characters: { gemini: { way: 'gemini-api', model: 'gemini-4-helium', effort: 'low' } } });
  const gemNoKey = createLlm({ table: gemTable, secrets: {}, home: T, cliDir: emptySetup, bins });
  ok(!gemNoKey.status('gemini').ready && gemNoKey.status('gemini').error === 'login' && /setup\.cmd key gemini/.test(gemNoKey.status('gemini').detail)
    && !gemNoKey.wayStatus('gemini-api').ready && gemNoKey.wayStatus('gemini-api').error === 'login'
    && !gemNoKey.wayStatus('no-such-way').ready && gemNoKey.wayStatus('no-such-way').error === 'spawn'
    && (await gemNoKey.check(['gemini-api']))['gemini-api'].error === 'login', 'gemini-api without key: login error via status & wayStatus');
  const gemKey = 'AIzaSyFAKEindex_gemini_key_0123456789abcdef';
  const gemParts = [{ text: 'thought', thought: true }, { text: '{"ok":true}', thoughtSignature: 'sig-idx-1' }];
  const gemLlm = createLlm({
    table: gemTable,
    secrets: { gemini_key: { value: gemKey, saved: '2026-12-25' } },
    home: T, cliDir: emptySetup, bins,
    apiFetch: async () => new Response(JSON.stringify({
      candidates: [{ finishReason: 'STOP', content: { role: 'model', parts: gemParts } }],
      usageMetadata: { promptTokenCount: 100, cachedContentTokenCount: 80, candidatesTokenCount: 10, thoughtsTokenCount: 5 },
    }), { status: 200, headers: { 'content-type': 'application/json' } }),
  });
  const gemChk = await gemLlm.check(['gemini-api']);
  const gemRes = await gemLlm.call({ tag: 'gemini', ...gemTable.characters.gemini, system: 'sys', turn: 'turn', timeoutMs: 5000 });
  ok(gemChk['gemini-api'].ok && gemLlm.status('gemini').ready && gemLlm.wayStatus('gemini-api').ready && gemRes.ok && gemRes.way === 'gemini-api' && gemRes.text === '{"ok":true}' && gemRes.usage?.cached === 80 && gemRes.usage?.output === 15 && gemRes.usage?.reasoning === 5 && JSON.stringify(gemRes.raw_parts) === JSON.stringify(gemParts),
    'gemini-api with key and no SDK folder: ready, wayStatus ready, check ok, call succeeds and forwards raw_parts', JSON.stringify({ gemChk, gemRes }));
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
  const l2 = createLlm({ table, secrets: {}, home: T, bins, log: (o) => lines.push(o) });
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
  ok(c['claude-cli'].ok && c['codex-cli'].ok && Object.keys(c).length === 3 && !c['celeris-decision'].ok && c['celeris-decision'].error === 'login', 'check: CLI login and optional decision key', JSON.stringify(c));
  ok(lines.some((o) => o.event === 'codex_helpers' && o.noLock === 0), 'check: the codex helper folders counted and logged');
  fs.writeFileSync(path.join(T, 'fake-login.txt'), 'apikey');
  fs.writeFileSync(path.join(T, 'fake-auth.json'), JSON.stringify({ loggedIn: false }));
  const c2 = await l2.check();
  ok(c2['codex-cli'].error === 'auth' && !l2.status('gpt').ready && c2['claude-cli'].error === 'login' && !l2.status('claude').ready, 'after a check, status reads its result (codex API-key → auth, claude logged out → login)');
  ok(l2.status('gpt').error === 'auth' && l2.status('claude').error === 'login' && l2.wayStatus('codex-cli').error === 'auth' && l2.wayStatus('claude-cli').error === 'login', 'after a check, status and wayStatus read the words check found');
  fs.rmSync(path.join(T, 'fake-auth.json'), { force: true });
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
  let calls = 0;
  let claudeSt = { way: 'claude-cli', model: 'm', effort: 'low', ready: false, error: 'timeout', detail: 'timeout: slow' };
  let gptSt = { way: 'codex-cli', model: 'm', effort: 'low', ready: false, error: 'login', detail: 'not logged in' };
  let geminiSt = { way: 'gemini-api', model: 'm', effort: 'low', ready: false, error: 'auth', detail: 'bad auth' };
  let grokSt = { way: 'openai-api', model: 'm', effort: 'low', ready: false, error: 'spawn', detail: 'spawn: missing' };
  const wayCalls = { 'claude-cli': 0, 'codex-cli': 0, 'gemini-api': 0, 'openai-api': 0 };
  const fakeLlm = {
    status: (id) => ({ claude: claudeSt, gpt: gptSt, gemini: geminiSt, grok: grokSt }[id]),
    check: async (ws) => {
      calls++;
      for (const w of ws || []) wayCalls[w] = (wayCalls[w] || 0) + 1;
      await new Promise((r) => setTimeout(r, 80));
      if (wayCalls['claude-cli'] >= 2 && ws?.includes('claude-cli')) claudeSt = { way: 'claude-cli', model: 'm', effort: 'low', ready: true, error: null, detail: '' };
      if (wayCalls['codex-cli'] >= 2 && ws?.includes('codex-cli')) gptSt = { way: 'codex-cli', model: 'm', effort: 'low', ready: true, error: null, detail: '' };
      if (wayCalls['gemini-api'] === 1 && ws?.includes('gemini-api')) geminiSt = { way: 'gemini-api', model: 'm', effort: 'low', ready: false, error: 'server', detail: '503' };
      else if (wayCalls['gemini-api'] >= 2 && ws?.includes('gemini-api')) geminiSt = { way: 'gemini-api', model: 'm', effort: 'low', ready: true, error: null, detail: '' };
    },
  };
  const sw = new Map([['gear_facts', 'body.gear_facts v 99 (reads v 1): gear values not known']]);
  const pf = createPreflight({ MEMBERS: { claude: { cli: 'claude' }, gpt: { cli: 'codex' }, gemini: { cli: 'gemini-api' }, grok: { cli: 'openai-api' } }, llm: fakeLlm, sideWarnings: sw, retryMs: 60 });
  pf.markChecked();
  const hBefore = pf.health();
  const mGrok = await pf.check('grok');   // permanent spawn error: must not recheck
  const callsAfterGrok = calls;
  // two concurrent checks coalesce into one; check takes 80ms (> retryMs 60ms) and stays timeout, so cooldown must still block immediate next call!
  const [mC1a, mC1b] = await Promise.all([pf.check('claude'), pf.check('claude')]);
  const callsAfterBurst = wayCalls['claude-cli'];
  const mCooldown = await pf.check('claude');   // immediately after completion: blocked by retryMs cooldown
  const callsDuringCooldown = wayCalls['claude-cli'];
  await new Promise((r) => setTimeout(r, 80));
  const mHealed = await pf.check('claude');     // after cooldown: retries once and heals
  // R5: login error also coalesces, respects cooldown, and auto-heals after re-login
  const [mG1a, mG1b] = await Promise.all([pf.check('gpt'), pf.check('gpt')]);
  const gptCallsAfterBurst = wayCalls['codex-cli'];
  const mGCooldown = await pf.check('gpt');
  const gptCallsDuringCooldown = wayCalls['codex-cli'];
  await new Promise((r) => setTimeout(r, 80));
  const mGHealed = await pf.check('gpt');
  // R5: auth -> server -> ready also auto-heals across retries
  const mGem1 = await pf.check('gemini');
  await new Promise((r) => setTimeout(r, 80));
  const mGemHealed = await pf.check('gemini');
  ok(callsAfterGrok === 0 && !mGrok.ok && callsAfterBurst === 1 && !mC1a.ok && !mC1b.ok && callsDuringCooldown === 1 && !mCooldown.ok && wayCalls['claude-cli'] === 2 && mHealed.ok && hBefore.side_warnings?.[0]?.includes('v 99'),
    'preflight: coalesces concurrent retries, enforces retryMs after completion even when check > retryMs, heals timeout after cooldown, skips permanent spawn, exposes side_warnings',
    JSON.stringify({ callsAfterGrok, callsAfterBurst, callsDuringCooldown, claudeCalls: wayCalls['claude-cli'], mHealed: mHealed.ok }));
  ok(gptCallsAfterBurst === 1 && !mG1a.ok && !mG1b.ok && gptCallsDuringCooldown === 1 && !mGCooldown.ok && wayCalls['codex-cli'] === 2 && mGHealed.ok
    && !mGem1.ok && mGem1.error === 'server' && wayCalls['gemini-api'] === 2 && mGemHealed.ok,
    'preflight R5: rechecks login/auth/server with coalescing and cooldown and auto-heals on recovery',
    JSON.stringify({ gptCallsAfterBurst, gptCallsDuringCooldown, codexCalls: wayCalls['codex-cli'], mGHealed: mGHealed.ok, mGem1Err: mGem1.error, mGemHealed: mGemHealed.ok }));
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `LLM INDEX: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
