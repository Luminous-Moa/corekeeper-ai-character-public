// llm/anthropic-api.mjs and llm/openai-api.mjs with a fake fetch (no request leaves this process, no model is called):
// the request body holds the brief and the turn byte for byte with one cache point on the brief (no fallbacks), the
// address and the credential headers are the same with and without ANTHROPIC_* / OPENAI_* variables in the
// environment, one request per call (no retry), replies and errors (401, 402, 429, 529, 500, a lost connection, a
// refusal, an empty answer, the time limit, an abort) become the layer's error word and a detail that protocol.cliErr
// reads as meant (the chat line within 80 characters), and the fake key appears 0 times in results or printed output.
// The SDKs come from Tools/ai-bridge-setup/node_modules (npm ci there); without them only the 'SDK missing' checks run.
// Run: node test/llm-api.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { createRequire } from 'node:module';
import { cliErr } from '../protocol.mjs';
import { loadSdk } from '../llm/api-common.mjs';
import { SETUP_DIR } from '../llm/home.mjs';
import * as A from '../llm/anthropic-api.mjs';
import * as O from '../llm/openai-api.mjs';
import * as G from '../llm/gemini-api.mjs';
import * as D from '../llm/decision-api.mjs';

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'llm-api-test-'));
// the temporary folder goes even when the run stops early (a failed check that throws, Ctrl+C)
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
process.once('SIGINT', () => process.exit(130));
process.env.AI_BRIDGE_HOME = T;
const printed = [];
for (const s of [process.stdout, process.stderr]) { const w = s.write.bind(s); s.write = (c, ...r) => { printed.push(String(c)); return w(c, ...r); }; }
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

const AKEY = 'sk-ant-api03-FAKEapi_test_key_0123456789abcdefghij';
const OKEY = 'sk-proj-FAKEapi_test_openai_0123456789abcdefghij';
const GKEY = 'AIzaSyFAKEapi_test_gemini_0123456789abcdef';
const ENV_NOISE = {
  ANTHROPIC_API_KEY: 'sk-ant-api03-FAKE-env-key-00000000000000', ANTHROPIC_AUTH_TOKEN: 'fake-env-auth-token', ANTHROPIC_BASE_URL: 'http://127.0.0.1:9/evil',
  OPENAI_API_KEY: 'sk-proj-FAKE-env-key-000000000000000000', OPENAI_BASE_URL: 'http://127.0.0.1:9/evil', OPENAI_ORG_ID: 'org-fake', OPENAI_PROJECT_ID: 'proj_fake', OPENAI_ADMIN_KEY: 'sk-admin-fake-00000000000000000000',
  ANTHROPIC_CUSTOM_HEADERS: 'X-Env-Header: from-env\nanthropic-beta: env-beta', OPENAI_CUSTOM_HEADERS: 'X-Env-Header: from-env\nOpenAI-Beta: env-beta',
  GEMINI_API_KEY: 'AIzaSyFAKE_env_gemini_key_000000000000000', GOOGLE_API_KEY: 'AIzaSyFAKE_env_google_key_000000000000000',
};
const withEnv = async (on, f) => { const old = {}; for (const k of Object.keys(ENV_NOISE)) { old[k] = process.env[k]; if (on) process.env[k] = ENV_NOISE[k]; else delete process.env[k]; } try { return await f(); } finally { for (const [k, v] of Object.entries(old)) if (v === undefined) delete process.env[k]; else process.env[k] = v; } };

const SYSTEM = '# 브리프\r\n규칙 한 줄\n' + '가나다 brief 줄\r\n'.repeat(4000) + '끝';
const TURN = '## 지금\n' + '보고 줄 라마바\r\n'.repeat(3000) + '마지막';
const sha = (s) => crypto.createHash('sha256').update(s, 'utf8').digest('hex');
const json = (status, o, headers = {}) => new Response(JSON.stringify(o), { status, headers: { 'content-type': 'application/json', ...headers } });
const fakeFetch = (reply) => { const seen = []; const f = async (url, init = {}) => { seen.push({ url: String(url), method: init.method, redirect: init.redirect, headers: Object.fromEntries(new Headers(init.headers).entries()), body: init.body ? JSON.parse(init.body) : null, rawBody: init.body }); return reply(init); }; f.seen = seen; return f; };
const hang = (init) => new Promise((_, rej) => { const s = init.signal; const go = () => rej(s.reason ?? new Error('aborted')); if (s?.aborted) go(); else s?.addEventListener('abort', go, { once: true }); });
const results = [];
const keep = (r) => { results.push(r); return r; };
const chatLine = (r) => `${r.error}: ${r.detail}`;

// ---------------------------------------------------------------- SDK missing (no npm ci): the call fails as spawn
{
  const empty = path.join(T, 'no-setup'); fs.mkdirSync(empty);
  const a = keep(await A.call({ model: 'm', effort: 'high', system: 's', turn: 't', timeoutMs: 1000, key: AKEY, cliDir: empty }));
  const o = keep(await O.call({ model: 'm', effort: 'high', system: 's', turn: 't', timeoutMs: 1000, key: OKEY, cliDir: empty }));
  ok(a.error === 'spawn' && a.detail === 'spawn: Anthropic API SDK 없음 — setup.cmd init' && o.error === 'spawn' && /OpenAI API SDK 없음/.test(o.detail), 'SDK not installed: spawn, "setup.cmd init"', `${a.detail} / ${o.detail}`);
  const ar = await A.ready({ key: AKEY, cliDir: empty }), or = await O.ready({ key: OKEY, cliDir: empty });
  ok(!ar.ok && ar.error === 'spawn' && !or.ok && or.error === 'spawn', 'ready(): false and error spawn without the SDK', `${ar.error} / ${or.error}`);
}

// an SDK in a folder above the setup folder (where module lookup would climb to) is never used
{
  const up = path.join(T, 'up'), setup = path.join(up, 'app', 'setup'), fake = path.join(up, 'node_modules', 'openai');
  fs.mkdirSync(fake, { recursive: true }); fs.mkdirSync(setup, { recursive: true });
  fs.writeFileSync(path.join(fake, 'package.json'), '{"name":"openai","version":"0.0.1-other","main":"index.js"}');
  fs.writeFileSync(path.join(fake, 'index.js'), 'class C { static APIError = class extends Error {} } module.exports = C; module.exports.default = C;');
  const climbs = createRequire(path.join(setup, 'package.json')).resolve('openai').startsWith(fake);
  ok(climbs && await loadSdk('openai', setup) === null, 'an openai package above the setup folder (module lookup finds it): not used, null');
}

const haveA = !!(await loadSdk('@anthropic-ai/sdk')), haveO = !!(await loadSdk('openai'));
if (!haveA || !haveO) console.log(`  SKIPPED: fake-fetch checks (${[!haveA && '@anthropic-ai/sdk', !haveO && 'openai'].filter(Boolean).join(', ')} not in Tools/ai-bridge-setup/node_modules — run npm ci there)`);

// ---------------------------------------------------------------- Direct body() / cacheKey() checks (SDK-independent)
{
  const PREFIX = '# 불변 접두부\n지도 스냅샷\n' + 'P'.repeat(200);
  // Anthropic: byte-identical without turnPrefix; 2nd ephemeral cache breakpoint when turnPrefix is non-empty
  const aLegacy = A.body({ model: 'claude-opus-5-5', effort: 'high', system: SYSTEM, turn: TURN });
  const aEmpty = A.body({ model: 'claude-opus-5-5', effort: 'high', system: SYSTEM, turn: TURN, turnPrefix: '' });
  const aPref = A.body({ model: 'claude-opus-5-5', effort: 'high', system: SYSTEM, turn: TURN, turnPrefix: PREFIX });
  ok(JSON.stringify(aLegacy) === JSON.stringify(aEmpty)
    && aLegacy.messages.length === 1 && aLegacy.messages[0].content === TURN
    && (JSON.stringify(aLegacy).match(/cache_control/g) || []).length === 1,
    'anthropic body(): omitted / empty turnPrefix produces byte-identical legacy request with 1 cache_control');
  ok(Array.isArray(aPref.messages[0].content) && aPref.messages[0].content.length === 2
    && aPref.messages[0].content[0].type === 'text' && aPref.messages[0].content[0].text === PREFIX
    && JSON.stringify(aPref.messages[0].content[0].cache_control) === '{"type":"ephemeral"}'
    && aPref.messages[0].content[1].type === 'text' && aPref.messages[0].content[1].text === TURN
    && !('cache_control' in aPref.messages[0].content[1])
    && JSON.stringify(aPref.system[0].cache_control) === '{"type":"ephemeral"}'
    && (JSON.stringify(aPref).match(/cache_control/g) || []).length === 2,
    'anthropic body(): non-empty turnPrefix adds 2nd ephemeral cache breakpoint before turn');

  // OpenAI: byte-identical without turnPrefix/cacheKeyHint; 2nd explicit cache breakpoint + cacheKeyHint when set
  const oLegacy = O.body({ model: 'gpt-6.1-terra', effort: 'high', system: SYSTEM, turn: TURN });
  const oEmpty = O.body({ model: 'gpt-6.1-terra', effort: 'high', system: SYSTEM, turn: TURN, turnPrefix: '', cacheKeyHint: '' });
  const oPref1 = O.body({ model: 'gpt-6.1-terra', effort: 'high', system: SYSTEM, turn: 'round 1', turnPrefix: PREFIX, cacheKeyHint: 'map_hash_1' });
  const oPref2 = O.body({ model: 'gpt-6.1-terra', effort: 'high', system: SYSTEM, turn: 'round 2', turnPrefix: PREFIX, cacheKeyHint: 'map_hash_1' });
  const oPrefOther = O.body({ model: 'gpt-6.1-terra', effort: 'high', system: SYSTEM, turn: 'round 1', turnPrefix: PREFIX, cacheKeyHint: 'map_hash_2' });
  ok(JSON.stringify(oLegacy) === JSON.stringify(oEmpty)
    && oLegacy.input[1].content.length === 1 && oLegacy.input[1].content[0].text === TURN
    && oLegacy.prompt_cache_key === 'ckai-' + sha(SYSTEM).slice(0, 16)
    && (JSON.stringify(oLegacy).match(/prompt_cache_breakpoint/g) || []).length === 1,
    'openai body(): omitted / empty turnPrefix produces byte-identical legacy request with 1 explicit breakpoint');
  ok(oPref1.input[0].content[0].prompt_cache_breakpoint?.mode === 'explicit'
    && oPref1.input[1].content.length === 2
    && oPref1.input[1].content[0].type === 'input_text' && oPref1.input[1].content[0].text === PREFIX
    && JSON.stringify(oPref1.input[1].content[0].prompt_cache_breakpoint) === '{"mode":"explicit"}'
    && oPref1.input[1].content[1].type === 'input_text' && oPref1.input[1].content[1].text === 'round 1'
    && !('prompt_cache_breakpoint' in oPref1.input[1].content[1])
    && (JSON.stringify(oPref1).match(/prompt_cache_breakpoint/g) || []).length === 2
    && oPref1.prompt_cache_key === oPref2.prompt_cache_key
    && oPref1.prompt_cache_key !== oLegacy.prompt_cache_key
    && oPref1.prompt_cache_key !== oPrefOther.prompt_cache_key
    && O.cacheKey(SYSTEM) === 'ckai-' + sha(SYSTEM).slice(0, 16),
    'openai body(): non-empty turnPrefix adds 2nd explicit cache breakpoint and cacheKeyHint stabilizes prompt_cache_key across rounds');

  // OpenAI multi-turn session: stateless session(persist:false) stays byte-identical (1 breakpoint),
  // persistent Turn 1 caches developer + Turn 1 (2 breakpoints), and Turn 2+ caches developer + last prior user + current user (3 breakpoints <= 4)
  const oSessOff = O.body({ model: 'gpt-6.1-terra', effort: 'high', system: SYSTEM, turn: TURN, session: { persist: false, messages: [] } });
  const oSessTurn1 = O.body({ model: 'gpt-6.1-terra', effort: 'high', system: SYSTEM, turn: TURN, session: { persist: true, messages: [] } });
  const oSessHist = O.body({
    model: 'gpt-6.2-sol', effort: 'medium', system: SYSTEM, turn: 'TURN_3',
    session: {
      persist: true,
      cacheTtl: '1h',
      messages: [
        { role: 'user', content: 'TURN_1' },
        { role: 'assistant', content: '{"goal":"g1"}' },
        { role: 'user', content: 'TURN_2' },
        { role: 'assistant', content: '{"goal":"g2"}' },
      ],
    },
  });
  ok(JSON.stringify(oSessOff) === JSON.stringify(oLegacy)
    && oSessTurn1.input[1].content[0].prompt_cache_breakpoint?.mode === 'explicit'
    && (JSON.stringify(oSessTurn1).match(/prompt_cache_breakpoint/g) || []).length === 2,
    'openai body(): stateless session stays 1-breakpoint byte-identical while persistent Turn 1 caches current user turn immediately (2 breakpoints)');
  ok(oSessHist.input.length === 6
    && oSessHist.input[0].role === 'developer' && oSessHist.input[0].content[0].prompt_cache_breakpoint?.mode === 'explicit'
    && oSessHist.input[1].role === 'user' && !('prompt_cache_breakpoint' in oSessHist.input[1].content[0])
    && oSessHist.input[2].role === 'assistant' && oSessHist.input[2].content === '{"goal":"g1"}'
    && oSessHist.input[3].role === 'user' && oSessHist.input[3].content[0].text === 'TURN_2' && oSessHist.input[3].content[0].prompt_cache_breakpoint?.mode === 'explicit'
    && oSessHist.input[4].role === 'assistant' && oSessHist.input[4].content === '{"goal":"g2"}'
    && oSessHist.input[5].role === 'user' && oSessHist.input[5].content[0].text === 'TURN_3' && oSessHist.input[5].content[0].prompt_cache_breakpoint?.mode === 'explicit'
    && (JSON.stringify(oSessHist).match(/prompt_cache_breakpoint/g) || []).length === 3
    && JSON.stringify(oSessHist.prompt_cache_options) === '{"mode":"explicit","ttl":"30m"}',
    'openai body(): multi-turn session.messages formats assistant as string EasyInputMessage and places 3 explicit cache breakpoints (developer, last prior user, current user)');
}

// ---------------------------------------------------------------- Anthropic
if (haveA) {
  const OKBODY = { id: 'msg_1', type: 'message', role: 'assistant', model: 'claude-opus-5-5', content: [{ type: 'thinking', thinking: '', signature: 'x' }, { type: 'text', text: '{"say":"네"}' }], stop_reason: 'end_turn', stop_details: null, usage: { input_tokens: 40, cache_read_input_tokens: 5000, cache_creation_input_tokens: 300, output_tokens: 25 } };
  const go = (fetch, o = {}) => A.call({ model: 'claude-opus-5-5', effort: 'high', system: SYSTEM, turn: TURN, timeoutMs: 5000, key: AKEY, fetch, ...o });
  const f1 = fakeFetch(() => json(200, OKBODY));
  const r = keep(await withEnv(true, () => go(f1)));
  const q = f1.seen[0], b = q?.body || {};
  ok(r.ok && r.text === '{"say":"네"}' && r.error === null && r.detail === '' && r.detail_raw === '', 'anthropic: ok, the text block only');
  ok(JSON.stringify(r.usage) === JSON.stringify({ input: 5340, cached: 5000, cache_write: 300, output: 25, reasoning: null }), 'anthropic usage: input = all, cached = reads, cache_write = writes', JSON.stringify(r.usage));
  ok(f1.seen.length === 1 && q.url === 'https://api.anthropic.com/v1/messages' && q.method === 'POST', 'anthropic: one POST to api.anthropic.com/v1/messages (env ANTHROPIC_BASE_URL ignored)', q?.url);
  // SDK 1.x (API version 2026-10-21) sends an API key as Authorization: Bearer
  ok(q.headers.authorization === `Bearer ${AKEY}` && !q.headers['x-api-key'] && !q.headers['anthropic-beta'], 'anthropic headers: Bearer = the stored key (not the env token or env key), no beta header');
  ok(b.system?.length === 1 && b.system[0].type === 'text' && sha(b.system[0].text) === sha(SYSTEM), 'anthropic body: one system block = the brief, byte for byte');
  ok(JSON.stringify(b.system[0].cache_control) === '{"type":"ephemeral"}' && (q.rawBody.match(/cache_control/g) || []).length === 1, 'anthropic body: one cache point, on the brief (5 min)');
  ok(b.messages?.length === 1 && b.messages[0].role === 'user' && sha(b.messages[0].content) === sha(TURN), 'anthropic body: one user message = the turn, byte for byte');
  ok(!('fallbacks' in b) && b.thinking?.type === 'adaptive' && b.output_config?.effort === 'high' && b.max_tokens === 16000 && b.model === 'claude-opus-5-5', 'anthropic body: no fallbacks; adaptive thinking, effort, max_tokens 16000, model');
  ok(Object.keys(b).sort().join(',') === 'max_tokens,messages,model,output_config,system,thinking', 'anthropic body: no other field', Object.keys(b).join(','));
  const f0 = fakeFetch(() => json(200, OKBODY));
  await withEnv(false, () => go(f0));
  const drop = (h) => Object.fromEntries(Object.entries(h).filter(([k]) => !/^x-stainless-(retry-count|timeout)$/.test(k)));
  ok(JSON.stringify(drop(f0.seen[0].headers)) === JSON.stringify(drop(q.headers)) && f0.seen[0].url === q.url && f0.seen[0].rawBody === q.rawBody, 'anthropic: address, headers and body the same without the ANTHROPIC_* variables');

  const cases = [
    ['401', () => json(401, { type: 'error', error: { type: 'authentication_error', message: `invalid x-api-key ${AKEY}` } }), 'login', 'login'],
    ['402', () => json(402, { type: 'error', error: { type: 'billing_error', message: 'credit balance too low' } }), 'limit', 'limit'],
    ['429', () => json(429, { type: 'error', error: { type: 'rate_limit_error', message: 'rate limited' } }, { 'retry-after': '1' }), 'limit', 'limit'],
    ['529', () => json(529, { type: 'error', error: { type: 'overloaded_error', message: 'Overloaded' } }), 'server', 'spawn'],
    ['500', () => json(500, { type: 'error', error: { type: 'api_error', message: 'boom' } }), 'server', 'spawn'],
    ['lost connection', () => { throw new TypeError(`fetch failed (key ${AKEY})`); }, 'server', 'spawn'],
    ['refusal', () => json(200, { ...OKBODY, content: [], stop_reason: 'refusal', stop_details: { type: 'refusal', category: 'cyber', explanation: 'no' } }), 'refusal', 'spawn'],
    ['empty answer', () => json(200, { ...OKBODY, content: [{ type: 'text', text: '  ' }] }), 'empty', 'spawn'],
  ];
  for (const [name, reply, error, word] of cases) {
    const f = fakeFetch(reply);
    const e = keep(await go(f));
    ok(e.ok === false && e.error === error && cliErr(e.detail) === word && f.seen.length === 1 && e.detail.length <= 120 && e.detail_raw.length <= 600,
      `anthropic ${name}: ${error}, cliErr → ${word}, one request`, `${e.error} | ${e.detail} | ${e.detail_raw.slice(0, 120)} | requests ${f.seen.length}`);
    if (error === 'login' || error === 'limit') ok(chatLine(e).length <= 80, `anthropic ${name}: the chat line within 80 (${chatLine(e).length}) "${chatLine(e)}"`);
  }
  const t0 = Date.now();
  const to = keep(await go(fakeFetch(hang), { timeoutMs: 300 }));
  ok(to.error === 'timeout' && cliErr(to.detail) === 'timeout' && Date.now() - t0 < 3000, `anthropic: time limit → timeout (${Date.now() - t0} ms)`, `${to.error} ${to.detail}`);
  const ac = new AbortController(); setTimeout(() => ac.abort(), 100);
  const ab = keep(await go(fakeFetch(hang), { signal: ac.signal }));
  ok(ab.error === 'aborted', 'anthropic: the caller\'s signal → aborted', `${ab.error} ${ab.detail}`);
  const nk = keep(await go(fakeFetch(() => json(200, OKBODY)), { key: '' }));
  ok(nk.error === 'login' && nk.detail === 'not logged in: Anthropic API 키 없음 — setup.cmd key anthropic' && cliErr(nk.detail) === 'login', 'anthropic: no key → login, setup.cmd key anthropic');
  const nt = keep(await go(fakeFetch(() => json(200, OKBODY)), { timeoutMs: NaN }));
  ok(nt.error === 'spawn' && /시간 한도가 올바르지 않음/.test(nt.detail), 'anthropic: timeoutMs NaN → spawn before any request');
  const rOk = await A.ready({ key: AKEY }), rNo = await A.ready({ key: '' });
  ok(rOk.ok && rOk.error === null && !rNo.ok && rNo.error === 'login', 'anthropic ready(): key and SDK there → ok/null, no key → not/login', `${rOk.error} / ${rNo.error}`);
}

// ---------------------------------------------------------------- OpenAI
if (haveO) {
  const OKBODY = { id: 'resp_1', object: 'response', created_at: 1, status: 'completed', model: 'gpt-6.1-terra', output: [{ type: 'reasoning', id: 'rs_1', summary: [] }, { type: 'message', id: 'msg_1', role: 'assistant', status: 'completed', content: [{ type: 'output_text', text: '{"say":"응"}', annotations: [] }] }], usage: { input_tokens: 6000, input_tokens_details: { cached_tokens: 5000, cache_write_tokens: 700 }, output_tokens: 40, output_tokens_details: { reasoning_tokens: 12 }, total_tokens: 6040 } };
  const go = (fetch, o = {}) => O.call({ model: 'gpt-6.1-terra', effort: 'medium', system: SYSTEM, turn: TURN, timeoutMs: 5000, key: OKEY, fetch, ...o });
  const f1 = fakeFetch(() => json(200, OKBODY));
  const r = keep(await withEnv(true, () => go(f1)));
  const q = f1.seen[0], b = q?.body || {};
  ok(r.ok && r.text === '{"say":"응"}', 'openai: ok, the output text', r.detail);
  ok(JSON.stringify(r.usage) === JSON.stringify({ input: 6000, cached: 5000, cache_write: 700, output: 40, reasoning: 12 }), 'openai usage: cached, cache_write, reasoning', JSON.stringify(r.usage));
  ok(f1.seen.length === 1 && q.url === 'https://api.openai.com/v1/responses' && q.method === 'POST', 'openai: one POST to api.openai.com/v1/responses (env OPENAI_BASE_URL ignored)', q?.url);
  ok(q.headers.authorization === `Bearer ${OKEY}` && !q.headers['openai-organization'] && !q.headers['openai-project'], 'openai headers: Bearer = the stored key; no organization / project (env ignored)');
  const dev = b.input?.[0], user = b.input?.[1];
  ok(b.input?.length === 2 && dev.role === 'developer' && dev.content.length === 1 && dev.content[0].type === 'input_text' && sha(dev.content[0].text) === sha(SYSTEM), 'openai body: the developer message = the brief, byte for byte');
  ok(JSON.stringify(dev.content[0].prompt_cache_breakpoint) === '{"mode":"explicit"}' && (q.rawBody.match(/prompt_cache_breakpoint/g) || []).length === 1, 'openai body: one explicit cache point, on the brief');
  ok(user.role === 'user' && user.content.length === 1 && sha(user.content[0].text) === sha(TURN), 'openai body: the user message = the turn, byte for byte');
  ok(b.store === false && !('instructions' in b) && b.reasoning?.effort === 'medium' && JSON.stringify(b.prompt_cache_options) === '{"mode":"explicit","ttl":"30m"}' && b.prompt_cache_key === 'ckai-' + sha(SYSTEM).slice(0, 16), 'openai body: store false, no instructions, effort, cache options, cache key from the brief');
  const f0 = fakeFetch(() => json(200, OKBODY));
  await withEnv(false, () => go(f0));
  const drop = (h) => Object.fromEntries(Object.entries(h).filter(([k]) => !/^x-stainless-(retry-count|timeout)$|^idempotency-key$/.test(k)));
  ok(JSON.stringify(drop(f0.seen[0].headers)) === JSON.stringify(drop(q.headers)) && f0.seen[0].url === q.url && f0.seen[0].rawBody === q.rawBody, 'openai: address, headers and body the same without the OPENAI_* variables');

  const err = (status, message, type) => () => json(status, { error: { message, type, code: null, param: null } });
  const cases = [
    ['401', err(401, `Incorrect API key provided: ${OKEY}`, 'invalid_request_error'), 'login', 'login'],
    ['429', err(429, 'Rate limit reached', 'requests'), 'limit', 'limit'],
    ['500', err(500, 'server error', 'server_error'), 'server', 'spawn'],
    ['lost connection', () => { throw new TypeError('fetch failed'); }, 'server', 'spawn'],
    ['refusal', () => json(200, { ...OKBODY, output: [{ type: 'message', id: 'm', role: 'assistant', status: 'completed', content: [{ type: 'refusal', refusal: '그건 못 함' }] }] }), 'refusal', 'spawn'],
    ['failed status', () => json(200, { ...OKBODY, status: 'failed', output: [], error: { code: 'server_error', message: 'x' } }), 'server', 'spawn'],
    ['empty answer', () => json(200, { ...OKBODY, status: 'incomplete', output: [], incomplete_details: { reason: 'max_output_tokens' } }), 'empty', 'spawn'],
  ];
  for (const [name, reply, error, word] of cases) {
    const f = fakeFetch(reply);
    const e = keep(await go(f));
    ok(e.ok === false && e.error === error && cliErr(e.detail) === word && f.seen.length === 1 && e.detail.length <= 120 && e.detail_raw.length <= 600,
      `openai ${name}: ${error}, cliErr → ${word}, one request`, `${e.error} | ${e.detail} | ${e.detail_raw.slice(0, 120)} | requests ${f.seen.length}`);
    if (error === 'login' || error === 'limit') ok(chatLine(e).length <= 80, `openai ${name}: the chat line within 80 (${chatLine(e).length}) "${chatLine(e)}"`);
  }
  const to = keep(await go(fakeFetch(hang), { timeoutMs: 300 }));
  ok(to.error === 'timeout' && cliErr(to.detail) === 'timeout', 'openai: time limit → timeout', `${to.error} ${to.detail}`);
  const ac = new AbortController(); setTimeout(() => ac.abort(), 100);
  const ab = keep(await go(fakeFetch(hang), { signal: ac.signal }));
  ok(ab.error === 'aborted', 'openai: the caller\'s signal → aborted', `${ab.error} ${ab.detail}`);
  const nk = keep(await go(fakeFetch(() => json(200, OKBODY)), { key: undefined }));
  ok(nk.error === 'login' && /setup\.cmd key openai/.test(nk.detail), 'openai: no key → login, setup.cmd key openai');
}

// ---------------------------------------------------------------- env header variables that name the SDK's own headers
if (haveA && haveO) {
  const clash = { ANTHROPIC_CUSTOM_HEADERS: `X-Foo: bar\nAuthorization: Bearer ${ENV_NOISE.ANTHROPIC_API_KEY}\nanthropic-version: 1999-01-01`, OPENAI_CUSTOM_HEADERS: 'openai-organization: org-env' };
  const old = {}; for (const k of Object.keys(clash)) { old[k] = process.env[k]; process.env[k] = clash[k]; }
  const fa = fakeFetch(() => json(200, {})), fo = fakeFetch(() => json(200, {}));
  const a = keep(await A.call({ model: 'claude-opus-5-5', effort: 'high', system: 's', turn: 't', timeoutMs: 5000, key: AKEY, fetch: fa }));
  const o = keep(await O.call({ model: 'gpt-6.1-terra', effort: 'low', system: 's', turn: 't', timeoutMs: 5000, key: OKEY, fetch: fo }));
  const ar = await A.ready({ key: AKEY }), or = await O.ready({ key: OKEY });
  for (const [k, v] of Object.entries(old)) if (v === undefined) delete process.env[k]; else process.env[k] = v;
  ok(a.error === 'spawn' && a.detail === 'spawn: 환경변수 ANTHROPIC_CUSTOM_HEADERS가 SDK 머리(Authorization)를 바꿈 — 지우고 다시 시작' && fa.seen.length === 0, 'ANTHROPIC_CUSTOM_HEADERS naming Authorization: refused before any request (not a wrong "key rejected")', a.detail);
  ok(o.error === 'spawn' && /OPENAI_CUSTOM_HEADERS가 SDK 머리\(openai-organization\)/.test(o.detail) && fo.seen.length === 0 && cliErr(o.detail) === 'spawn', 'OPENAI_CUSTOM_HEADERS naming openai-organization: refused before any request', o.detail);
  ok(!ar.ok && ar.error === 'spawn' && !or.ok && or.error === 'spawn', 'ready() on SDK custom header clash: error spawn (not login)', `${ar.error} / ${or.error}`);
}

// ---------------------------------------------------------------- a junction on the way to the setup folder
if (process.platform === 'win32' && haveO) {
  const jx = path.join(T, 'jx');
  fs.symlinkSync(SETUP_DIR, jx, 'junction');
  ok(typeof (await loadSdk('openai', jx)) === 'function', 'the setup folder reached through a junction: the SDK is still found');
  fs.rmSync(jx, { recursive: false, force: true });
}

// ---------------------------------------------------------------- Gemini (built-in fetch, no external SDK)
{
  const PREFIX = '# 불변 접두부\n지도 스냅샷\n';
  const gLegacy = G.body({ effort: 'low', system: SYSTEM, turn: TURN });
  const gPref = G.body({ effort: 'low', system: SYSTEM, turn: TURN, turnPrefix: PREFIX });
  const sigParts = [{ text: 'hidden', thought: true }, { text: '{"goal":"g1"}', thoughtSignature: 'sig-turn-1' }];
  const gHist = G.body({
    effort: 'medium', system: SYSTEM, turn: 'TURN_3',
    session: {
      persist: true,
      messages: [
        { role: 'user', content: 'TURN_1' },
        { role: 'assistant', content: '{"goal":"g1"}', parts: sigParts },
        { role: 'user', content: 'TURN_2' },
        { role: 'assistant', content: '{"goal":"g2"}' },
      ],
    },
  });
  ok(sha(gLegacy.systemInstruction.parts[0].text) === sha(SYSTEM)
    && gLegacy.contents.length === 1 && gLegacy.contents[0].role === 'user' && sha(gLegacy.contents[0].parts[0].text) === sha(TURN)
    && gLegacy.generationConfig?.thinkingConfig?.thinkingLevel === 'low',
    'gemini body(): systemInstruction, single user content, thinkingLevel');
  ok(gPref.contents[0].parts.length === 2 && gPref.contents[0].parts[0].text === PREFIX && sha(gPref.contents[0].parts[1].text) === sha(TURN),
    'gemini body(): non-empty turnPrefix adds leading part before turn');
  ok(gHist.contents.length === 5
    && gHist.contents[0].role === 'user' && gHist.contents[0].parts[0].text === 'TURN_1'
    && gHist.contents[1].role === 'model' && JSON.stringify(gHist.contents[1].parts) === JSON.stringify(sigParts)
    && gHist.contents[2].role === 'user' && gHist.contents[2].parts[0].text === 'TURN_2'
    && gHist.contents[3].role === 'model' && JSON.stringify(gHist.contents[3].parts) === JSON.stringify([{ text: '{"goal":"g2"}' }])
    && gHist.contents[4].role === 'user' && gHist.contents[4].parts[0].text === 'TURN_3'
    && gHist.generationConfig?.thinkingConfig?.thinkingLevel === 'medium',
    'gemini body(): multi-turn session.messages preserves assistant raw parts (thoughtSignature) and falls back to [{text}]');

  const OKBODY = {
    candidates: [{
      content: { role: 'model', parts: [{ text: 'hidden thought', thought: true }, { text: '{"say":"안녕"}', thoughtSignature: 'sig' }] },
      finishReason: 'STOP',
    }],
    usageMetadata: { promptTokenCount: 6000, cachedContentTokenCount: 5200, candidatesTokenCount: 28, thoughtsTokenCount: 45, totalTokenCount: 6073 },
  };
  const go = (fetch, o = {}) => G.call({ model: 'gemini-4-helium', effort: 'low', system: SYSTEM, turn: TURN, timeoutMs: 5000, key: GKEY, fetch, ...o });
  const f1 = fakeFetch(() => json(200, OKBODY));
  const r = keep(await withEnv(true, () => go(f1)));
  const q = f1.seen[0];
  ok(r.ok && r.text === '{"say":"안녕"}' && r.error === null && r.detail === '' && r.detail_raw === ''
    && JSON.stringify(r.raw_parts) === JSON.stringify(OKBODY.candidates[0].content.parts),
    'gemini: ok, excludes thought:true from text while returning raw_parts');
  ok(JSON.stringify(r.usage) === JSON.stringify({ input: 6000, cached: 5200, cache_write: 0, output: 73, reasoning: 45 }), 'gemini usage: input, cached, cache_write 0, output = candidates+thoughts (73), reasoning (45)', JSON.stringify(r.usage));
  ok(f1.seen.length === 1 && q.url === 'https://generativelanguage.googleapis.com/v1beta/models/gemini-4-helium:generateContent' && !q.url.includes(GKEY) && q.method === 'POST' && q.redirect === 'error', 'gemini: one POST to generativelanguage.googleapis.com with redirect:error (key not in URL)', `${q?.url} redirect=${q?.redirect}`);
  ok(q.headers['x-goog-api-key'] === GKEY && q.headers['content-type'] === 'application/json', 'gemini headers: x-goog-api-key = stored key (env GEMINI_API_KEY/GOOGLE_API_KEY ignored)');
  const f0 = fakeFetch(() => json(200, OKBODY));
  await withEnv(false, () => go(f0));
  ok(JSON.stringify(f0.seen[0].headers) === JSON.stringify(q.headers) && f0.seen[0].url === q.url && f0.seen[0].rawBody === q.rawBody, 'gemini: address, headers and body identical with or without env vars');

  const gErr = (status, message, errStatus, details) => () => json(status, { error: { code: status, message, status: errStatus, ...(details ? { details } : {}) } });
  const cases = [
    ['400 API_KEY_INVALID', gErr(400, `API key not valid: ${GKEY}`, 'INVALID_ARGUMENT', [{ reason: 'API_KEY_INVALID' }]), 'login', 'login'],
    ['401', gErr(401, `Unauthorized ${GKEY}`, 'UNAUTHENTICATED'), 'login', 'login'],
    ['403', gErr(403, 'Permission denied', 'PERMISSION_DENIED'), 'login', 'login'],
    ['402', gErr(402, 'Billing limit', 'FAILED_PRECONDITION'), 'limit', 'limit'],
    ['429', gErr(429, 'Quota exceeded', 'RESOURCE_EXHAUSTED'), 'limit', 'limit'],
    ['500', gErr(500, 'Internal error', 'INTERNAL'), 'server', 'spawn'],
    ['bad json', () => new Response('not json', { status: 200, headers: { 'content-type': 'text/plain' } }), 'server', 'spawn'],
    ['lost connection', () => { throw new TypeError(`fetch failed (${GKEY})`, { cause: { code: 'ECONNRESET' } }); }, 'server', 'spawn'],
    ['prompt block', () => json(200, { promptFeedback: { blockReason: 'SAFETY' }, usageMetadata: OKBODY.usageMetadata }), 'refusal', 'spawn'],
    ['candidate safety', () => json(200, { candidates: [{ finishReason: 'SAFETY', content: { parts: [] } }], usageMetadata: OKBODY.usageMetadata }), 'refusal', 'spawn'],
    ['candidate safety non-array parts', () => json(200, { candidates: [{ finishReason: 'SAFETY', content: { parts: 'not-an-array' } }], usageMetadata: OKBODY.usageMetadata }), 'refusal', 'spawn'],
    ['missing finishReason', () => json(200, { candidates: [{ content: { parts: [{ text: '{"say":"잘림"}' }] } }], usageMetadata: OKBODY.usageMetadata }), 'server', 'spawn'],
    ['STOP non-array parts', () => json(200, { candidates: [{ finishReason: 'STOP', content: { parts: 'not-an-array' } }], usageMetadata: OKBODY.usageMetadata }), 'empty', 'spawn'],
    ['truncated MAX_TOKENS', () => json(200, { candidates: [{ finishReason: 'MAX_TOKENS', content: { parts: [{ text: '{"say":"중간에 잘' }] } }], usageMetadata: OKBODY.usageMetadata }), 'server', 'spawn'],
    ['empty answer', () => json(200, { candidates: [{ finishReason: 'MAX_TOKENS', content: { parts: [{ text: '  ' }] } }], usageMetadata: OKBODY.usageMetadata }), 'empty', 'spawn'],
  ];
  for (const [name, reply, error, word] of cases) {
    const f = fakeFetch(reply);
    const e = keep(await go(f));
    ok(e.ok === false && e.error === error && cliErr(e.detail) === word && f.seen.length === 1 && e.detail.length <= 120 && e.detail_raw.length <= 600,
      `gemini ${name}: ${error}, cliErr → ${word}, one request`, `${e.error} | ${e.detail} | ${e.detail_raw.slice(0, 120)} | requests ${f.seen.length}`);
    if (error === 'login' || error === 'limit') ok(chatLine(e).length <= 80, `gemini ${name}: the chat line within 80 (${chatLine(e).length}) "${chatLine(e)}"`);
    if (name === '500') ok(e.detail === 'server error: Gemini API 오류(500 INTERNAL)', 'gemini 500: detail includes errStatus', e.detail);
    if (name === 'bad json') ok(e.detail_raw === 'not json', 'gemini bad json: detail_raw is rawText only (no JS parse exception message)', e.detail_raw);
    if (name === 'lost connection') ok(e.detail_raw.includes('(ECONNRESET)'), 'gemini lost connection: detail_raw includes cause.code', e.detail_raw);
    if (name === 'candidate safety non-array parts') ok(e.usage?.output === 73, 'gemini SAFETY with non-array parts: refusal with usage preserved', JSON.stringify(e));
    if (name === 'missing finishReason') ok(e.detail === 'server error: Gemini API 응답이 중간에 끊김 (none)' && e.usage?.output === 73, 'gemini missing finishReason: server error (none) with usage preserved', JSON.stringify(e));
    if (name === 'truncated MAX_TOKENS') ok(e.detail === 'server error: Gemini API 응답이 중간에 끊김 (MAX_TOKENS)' && e.usage?.output === 73, 'gemini MAX_TOKENS truncated text: server error with usage preserved', JSON.stringify(e));
  }
  const to = keep(await go(fakeFetch(hang), { timeoutMs: 300 }));
  ok(to.error === 'timeout' && cliErr(to.detail) === 'timeout', 'gemini: time limit → timeout', `${to.error} ${to.detail}`);
  const ac = new AbortController(); setTimeout(() => ac.abort(), 100);
  const ab = keep(await go(fakeFetch(hang), { signal: ac.signal }));
  ok(ab.error === 'aborted', 'gemini: caller signal → aborted', `${ab.error} ${ab.detail}`);
  const nk = keep(await go(fakeFetch(() => json(200, OKBODY)), { key: '' }));
  ok(nk.error === 'login' && /setup\.cmd key gemini/.test(nk.detail), 'gemini: no key → login, setup.cmd key gemini');
  const nt = keep(await go(fakeFetch(() => json(200, OKBODY)), { timeoutMs: NaN }));
  ok(nt.error === 'spawn' && /시간 한도가 올바르지 않음/.test(nt.detail), 'gemini: timeoutMs NaN → spawn before any request');
  const rOk = await G.ready({ key: GKEY }), rNo = await G.ready({ key: '' });
  ok(rOk.ok && rOk.error === null && !rNo.ok && rNo.error === 'login', 'gemini ready(): key there → ok/null, no key → not/login');
}

// ---------------------------------------------------------------- decision models: one multiple-choice question
for (const [way, model, url, field, header, value, keyCmd, shape] of [
  ['gemini-decision', 'gemini-decision-1', 'https://generativelanguage.googleapis.com/v1beta/decisions', 'input', 'x-goog-api-key', GKEY, 'gemini', 'criteria'],
  ['liquid-decision', 'd1.3-ultra', 'https://api.liquid.ai/decisions/v1/systemone', 'state', 'authorization', `Bearer ${GKEY}`, 'liquid', 'criteria'],
  ['celeris-decision', 'celeris-1.1-decision', 'https://inference.celeris.ai/celeris-1-decision/v1/decisions', 'input', 'authorization', `Bearer ${GKEY}`, 'celeris', 'array']]) {
  const choices = [{ code: 'c1', text: '북' }, { code: 'c3', text: '동' }];
  const go = (fetch, o = {}) => D.call({ way, model, effort: 'none', system: '하나 고른다', turn: '상황', choices, timeoutMs: 5000, key: GKEY, fetch, ...o });
  const okAns = shape === 'array'
    ? { answers: [{ name: 'm', choice: 'c3', probabilities: [{ value: 'c1', probability: 0.29 }, { value: 'c3', probability: 0.7142 }] }] }
    : { answers: { m: { choice: 'c3', probabilities: { c1: 0.29, c3: 0.7142 } } } };
  const wantBody = shape === 'array'
    ? { model, [field]: '상황', questions: [{ name: 'm', type: 'choice', instructions: '하나 고른다', choices: [{ value: 'c1', description: '북' }, { value: 'c3', description: '동' }] }] }
    : { model, [field]: '상황', questions: { m: { type: 'choice', instructions: '하나 고른다', criteria: { c1: '북', c3: '동' } } } };
  const emptyAns = shape === 'array' ? { answers: [] } : { answers: {} };
  const f = fakeFetch(() => json(200, okAns)), r = keep(await go(f)), q = f.seen[0];
  ok(r.ok && r.text === '{"pick":"c3","why":"확률 0.71"}' && r.usage === null, `${way}: the choice and its probability as text`, JSON.stringify(r));
  ok(f.seen.length === 1 && q.url === url && q.method === 'POST' && q.redirect === 'error' && q.headers[header] === value
    && JSON.stringify(JSON.parse(q.rawBody)) === JSON.stringify(wantBody), `${way}: one POST, the key in its header, the body`, q?.rawBody);
  const errors = [['401', () => json(401, { error: `bad ${GKEY}` }), 'login'], ['400 with a wrong key', () => json(400, { error: { message: 'API key not valid' } }), 'login'], ['429', () => json(429, {}), 'limit'], ['500', () => json(500, {}), 'server'],
    ['not JSON', () => new Response('x', { status: 200 }), 'server'], ['no choice', () => json(200, emptyAns), 'empty'], ['a lost connection', () => { throw new TypeError(`fetch failed ${GKEY}`); }, 'server']];
  const alive = setInterval(() => {}, 1000);   // the time limit's own timer does not keep a process running
  const got = []; for (const [, reply] of errors) got.push(keep(await go(fakeFetch(reply))).error);
  got.push(keep(await go(fakeFetch(hang), { timeoutMs: 200 })).error);
  const ac = new AbortController(); setTimeout(() => ac.abort(), 100);
  got.push(keep(await go(fakeFetch(hang), { signal: ac.signal })).error);
  clearInterval(alive);
  ok(JSON.stringify(got) === JSON.stringify([...errors.map((e) => e[2]), 'timeout', 'aborted']), `${way}: the layer's error words (${got.join(', ')})`);
  const none = keep(await go(f, { key: '' })), no = keep(await go(f, { choices: undefined }));
  ok(none.error === 'login' && none.detail.endsWith(`setup.cmd key ${keyCmd}`) && no.error === 'spawn' && f.seen.length === 1 && D.ready({ way, key: 'k' }).ok, `${way}: no key → login, no choices → spawn, no request`);
}

// ---------------------------------------------------------------- the keys never show
const all = JSON.stringify(results);
ok(!all.includes(AKEY) && !all.includes(OKEY) && !all.includes(GKEY), `results (${results.length}): the fake keys 0 times in text, detail, detail_raw`);
fs.rmSync(T, { recursive: true, force: true });
const out = printed.join('');
ok(!out.includes(AKEY) && !out.includes(OKEY) && !out.includes(GKEY), 'all printed output: the fake keys 0 times');
console.log(fails ? `${fails}/${checks} FAILED` : `LLM API: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
