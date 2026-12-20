// The bridge's wiring with a fake CLI (no real CLI, no game): memory_index in the turn, a recall answered with the
// results, the answer to the mod without recall/prefetch, recall_summary last, a prefetch attached once to the next
// request, the retry after a cap parse with 0 searches, a closed connection stopping the decision.
// Run: node test/bridge-wiring.test.mjs with a temporary bridge home and a fake CLI.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import http from 'node:http';
import net from 'node:net';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { readTailLines, resolvePort } from '../bridge.mjs';
import { makePlanBody } from './report-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const KG = process.env.KG_DATA || path.resolve(HERE, '..', '..', 'knowledge', 'data');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'bridge-wiring-'));
{
  const file = path.join(T, 'tail.jsonl');
  ok(readTailLines(file).length === 0, 'missing log has no lines');
  fs.writeFileSync(file, '');
  ok(readTailLines(file).length === 0, 'empty log has no lines');
  const data = '앞한글\n첫째\n\n둘째\n셋째\n';
  fs.writeFileSync(file, data);
  const bytes = Buffer.byteLength(data);
  ok(readTailLines(file, bytes).join('|') === '앞한글|첫째|둘째|셋째', 'whole file at byte limit skips blank lines');
  const limit = bytes - Buffer.byteLength('앞') - 1;
  ok(readTailLines(file, limit).join('|') === '첫째|둘째|셋째', 'discard the partial line starting inside a Korean character');
  ok(readTailLines(file, limit, 2).join('|') === '둘째|셋째', 'return only the last two complete lines');
  ok(readTailLines(file, 3).length === 0, 'no complete line in the byte window');
}

const W = 'b'.repeat(32), dir = path.join(T, 'AIPlayers', W, 'claude');
fs.mkdirSync(dir, { recursive: true });
const ev = (id, kind, play, ents, d, run = null, src = 'game') => JSON.stringify({ id, sess: 's', t: 1, play, world: W, char: 'claude', kind, run, ents, src, d });
fs.writeFileSync(path.join(dir, 'events.jsonl'), [
  ev(1, 'down', 100, ['enemy:Caveling', 'cell:-5,7', 'area:Slime'], { cause: 'x (-70.2,120.4) y', enemies: ['Caveling'], c: { hp: 100, tlv: 1, wlv: 1, alv: 0 } }),
  ev(2, 'fight', 110, ['enemy:Caveling', 'cell:-5,7', 'area:Slime'], { secs: 9, enemies: { Caveling: 1 }, with: [], downs: 1, c: { hp: 100, tlv: 1, wlv: 1, alv: 0 } }),
].join('\n') + '\n');
fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 600 }));
fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: [3050], heldId: [] }));
fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({ aiPlayers: path.join(T, 'AIPlayers'), kgData: KG, promptSelect: false, memSqlRead: 'off' }));   // memsql 기본 켬 (2026-11-25): the memory files' path pinned (memSqlRead off: the bytes of before); the wiring as it was; prompt selection has its own test (select.test.mjs)
// the fake CLI: answers from what the turn contains
fs.writeFileSync(path.join(T, 'fake.mjs'), `
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
export default async function (member, brief, turn, sec) {
  const rid = +(turn.match(/보고 번호 (\\d+)/) || [])[1];
  const FOR = { report: rid, goal_rev: 1 };
  const j = (o) => ({ ok: true, text: JSON.stringify(o), ms: 20, detail: '', usage: { input: brief.length + turn.length, output: 7 } });
  if (rid === 50) return j({ decision: 'hold', for: FOR, why: (brief.includes('[[') ? 'markers ' : '') + (brief.includes('memory_index') ? 'index-brief' : 'plain-brief') + (turn.includes('memory_index') ? ' index-turn' : ' no-index-turn') });
  if (rid === 60) return j({ decision: 'set', for: FOR, plan: [{ do: 'gather', item: 'Wood', count: 15 }, { do: 'craft', item: 'WoodHelm', count: 1 }], order: 'follow', problem: 'p', why: 'plan', avoid: [{ at: 'tile:54,5', r: 6, why: '브루트' }], base: [{ do: 'add_outpost' }], coop: [{ op: 'notify', id: 'c1', note: '북쪽으로 우회하자' }] });   // 실게임2 N4; 검수 작은 것 10: avoid; 제작쪽 검수 1 S5: base; coop plan.jsonl logging
  if (rid === 61) return j(turn.includes('답에 "gear"(tidy_ask.gear') && !turn.includes('"stash"(tidy_ask.') ? { decision: 'keep', for: FOR, stash: { Torch: false, Mushroom: 5 }, gear: { u1: 'unused' }, why: 'tidy-line' } : { decision: 'keep', for: FOR, why: 'no-tidy-line' });   // unusedfix-8: the tidy_ask line, stash / gear in plan.jsonl
  if (rid === 70) return j({ decision: 'hold', for: FOR, why: (brief.includes('보고 줄이기(보고에') ? 'slim-brief' : 'plain-brief') + (brief.includes('보고 줄이기(보고에') && brief.indexOf('보고 줄이기(보고에') < brief.indexOf('작업량·계획 길이') ? ' before-tail' : '') });   // 보고 줄이기 B3
  if (rid === 9) { await sleep(3000); return j({ decision: 'hold', for: FOR }); }       // slow: the test closes the connection
  if (rid === 3 || rid === 4) return j({ decision: 'recall', for: FOR, recall: [{ q: 'about', target: 'o:3050' }] });   // always recall
  if (turn.includes('검색 결과:')) return j({ decision: 'set', for: FOR, goal: { do: 'explore' }, why: 'error "answer" test', prefetch: [{ q: 'near', place: 'here' }] });
  if (rid === 1) return j({ decision: 'recall', for: FOR, recall: [{ q: 'about', target: 'o:3050' }], why: '동굴인 확인' });
  return j({ decision: 'hold', for: FOR, why: turn.includes('prefetched (') ? 'saw prefetch' : 'no prefetch' });
}`);

const PORT = await new Promise((res, rej) => { const s = net.createServer(); s.unref(); s.on('error', rej); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => res(p)); }); });
const REAL = path.join(HERE, '..', 'logs', 'plan.jsonl');
const sizeOf = (f) => { try { return fs.statSync(f).size; } catch { return -1; } };
const before = { size: sizeOf(REAL), realChanged: () => sizeOf(REAL) !== before.size };
const childEnv = { ...process.env };
delete childEnv.AI_BRIDGE_LOGS;
const child = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], {
  env: { ...childEnv, AI_BRIDGE_HOME: T, AI_BRIDGE_PORT: String(PORT), AI_BRIDGE_CONFIG: path.join(T, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), MEM_FRONT: '0', AI_BRIDGE_MEMBERS: 'claude' },
  stdio: ['ignore', 'pipe', 'pipe'],
});
let outText = '';
child.stdout.on('data', (d) => (outText += d)); child.stderr.on('data', (d) => (outText += d));
await new Promise((r) => { const t = setInterval(() => { if (outText.includes('listening')) { clearInterval(t); r(); } }, 50); setTimeout(() => { clearInterval(t); r(); }, 15000); });
ok(outText.includes('listening'), 'bridge started with the fake CLI', outText.slice(0, 400));

function post(body, { abortAfterMs } = {}) {
  return new Promise((resolve) => {
    const data = JSON.stringify(body);
    const req = http.request({ host: '127.0.0.1', port: PORT, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json' } }, (res) => {
      let t = ''; res.on('data', (d) => (t += d)); res.on('end', () => resolve({ status: res.statusCode, text: t }));
    });
    req.on('error', () => resolve({ status: 0, text: '' }));
    if (abortAfterMs) setTimeout(() => req.destroy(), abortAfterMs);
    req.end(data);
  });
}
const rep = (rid, extra = {}) => makePlanBody({
  member: 'claude', world: W, report_id: rid, goal_rev: 1,
  report: {
    wake: { trigger: 'goal_done', ...(extra.wake || {}) },
    timeline: extra.timeline ?? [],
    state: {
      work: { ...(extra.state?.work || {}) },
      body: { me: { hp: '100/100', tile: '-70,121', ...(extra.state?.body?.me || {}) }, ...(extra.state?.body || {}) },
      world: { ...(extra.state?.world || {}) },
    },
    recent: { ...(extra.recent || {}) },
  },
});

// 1. recall -> set, prefetch carried
const r1 = await post(rep(1));
const j1 = JSON.parse(r1.text);
ok(j1.ok && j1.answer?.decision === 'set' && j1.searches === 1 && j1.calls === 2, `recall -> set (searches ${j1.searches}, calls ${j1.calls})`);
ok(!('recall' in j1.answer) && !('prefetch' in j1.answer), 'answer to the mod without recall/prefetch');
ok(j1.index_chars > 0 && j1.recall_summary.includes('about o:3050'), `memory_index in the turn (${j1.index_chars} chars), recall_summary "${j1.recall_summary}"`);
const iErr = r1.text.indexOf('"error":'), iAns = r1.text.indexOf('"answer":'), iSum = r1.text.indexOf('"recall_summary":');
ok(iAns < iErr && iErr < iSum && !/"/.test(j1.recall_summary), 'answer, then error, then recall_summary (the mod reads the first keys by hand)');
// 2. the next request gets the prefetch once
const j2 = JSON.parse((await post(rep(2))).text);
ok(j2.answer?.why === 'saw prefetch' && j2.prefetch_used, 'next request: prefetched attached');
const j2b = JSON.parse((await post(rep(5))).text);
ok(j2b.answer?.why === 'no prefetch' && !j2b.prefetch_used, 'the one after: not again (used once)');
// 3. always recall: cap -> parse; the mod's retry gets 0 searches
const j3 = JSON.parse((await post(rep(3))).text);
ok(j3.error === 'parse' && /검색은 한 판단에/.test(j3.detail) && j3.searches === 2 && j3.calls === 4, `cap: parse with a plain detail (calls ${j3.calls}, searches ${j3.searches})`);
// the mod's reader is checked against fixtures/plan/cases.expect.json (refactor S1): the real replies have the fixtures' keys, in order
{ const fx = JSON.parse(fs.readFileSync(path.join(HERE, 'fixtures', 'plan', 'cases.expect.json'), 'utf8')).cases;
  // model / effort are left out of the reply when the CLI does not say them (the fake CLI here never does)
  const ks = (o) => Object.keys(o).filter((k) => k !== 'model' && k !== 'effort').join();
  const keys = (name) => ks(JSON.parse(fx.find((c) => c.name === name).body));
  ok(ks(j1) === keys('ok-set-gather'), 'a set reply has the keys of fixture ok-set-gather, in order', ks(j1));
  ok(ks(j3) === keys('env-parse'), 'a parse reply has the keys of fixture env-parse, in order', ks(j3)); }
const j4 = JSON.parse((await post(rep(4, { wake: { trigger: 'retry' }, timeline: [{ kind: 'answer_rejected', ago_s: 0, reason: '답 형식 오류: ' + j3.detail }] }))).text);
ok(j4.searches === 0 && j4.error === 'parse', `retry after the cap: 0 searches (searches ${j4.searches}, calls ${j4.calls})`);
// 4. bad world id: no memory, still an answer
const j5 = JSON.parse((await post({ ...rep(6), world: '../../etc' })).text);
ok(j5.ok && j5.index_chars === 0, 'a world id that is not 32 hex: no memory used, still answered');
// 4b. a plan answer (실게임2 N4): the log keeps the plan, order and problem
const j60 = JSON.parse((await post(rep(60))).text);
ok(j60.ok && j60.answer?.plan?.length === 2, `plan answer reaches the mod (${j60.error || ''})`);
// 4c. unusedfix-8: a report with tidy_ask (bag + gear) — the turn asks only for gear, the answer can still include stash
const j61 = JSON.parse((await post(rep(61, { state: { body: { tidy_ask: { how: 'h', bag: 'Torch 12, Mushroom 7', gear: ['u1 WoodMiningPick'] } } } }))).text);
// 5. the mod closes the connection: the decision stops
const t0 = Date.now();
const r9 = await post(rep(9), { abortAfterMs: 400 });
ok(r9.status === 0 && Date.now() - t0 < 2000, 'closed connection returns at once on the mod side');
await new Promise((r) => setTimeout(r, 3500));
const logs = fs.readFileSync(path.join(T, 'logs', 'plan.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
const l9 = logs.filter((l) => l.report_id === 9 && l.member === 'claude').at(-1);
ok(l9 && l9.error === 'aborted', `the decision logged as aborted (${l9?.error})`);
const l1 = logs.filter((l) => l.report_id === 1).at(-1);
ok(l1 && l1.rounds === 1 && l1.recall?.[0]?.queries?.[0]?.q === 'about' && Array.isArray(l1.calls), 'plan.jsonl has rounds, queries and calls');
{ const withRep = logs.filter((l) => l.report_id != null && l.cli), hs = new Set(withRep.map((l) => l.sys_hash));   // 2026-11-12 plan-cache
  ok(withRep.length >= 3 && withRep.every((l) => /^[0-9a-f]{8}$/.test(l.sys_hash) && l.sys_chars > 0) && hs.size === 1, `plan.jsonl: sys_hash and sys_chars of the system prompt; selection off sends one system prompt to every call (${[...hs].join(',')})`); }
const l60 = logs.filter((l) => l.report_id === 60).at(-1);
ok(l60 && l60.answer?.plan?.length === 2 && l60.answer.plan[1].item === 'WoodHelm' && l60.answer.order === 'follow' && l60.answer.problem === 'p', 'plan.jsonl answer keeps the plan, order and problem (실게임2 N4)');
ok(l60?.answer?.avoid?.length === 1 && l60.answer.avoid[0].at === 'tile:54,5' && l60.answer.avoid[0].r === 6 && j60.answer?.avoid?.[0]?.at === 'tile:54,5', 'plan.jsonl answer keeps avoid, and avoid reaches the mod (검수 작은 것 10)');
ok(l60?.answer?.base?.[0]?.do === 'add_outpost' && j60.answer?.base?.[0]?.do === 'add_outpost', 'plan.jsonl answer keeps base (the world base actions), and base reaches the mod (제작쪽 검수 1 S5)');
ok(l60?.answer?.coop?.length === 1 && l60.answer.coop[0].op === 'notify' && l60.answer.coop[0].id === 'c1' && l60.answer.coop[0].note === '북쪽으로 우회하자' && j60.answer?.coop?.[0]?.op === 'notify', 'plan.jsonl answer keeps coop, and coop reaches the mod');
{ const l61 = logs.filter((l) => l.report_id === 61).at(-1);   // unusedfix-8 (cause-8 1-4): plan.jsonl keeps stash and gear; a line whose answer has none gets no such keys
  ok(j61.answer?.why === 'tidy-line' && j61.answer?.stash?.Torch === false && j61.answer?.gear?.u1 === 'unused', `a report with tidy_ask: the turn has the tidy line, stash / gear reach the mod (${j61.answer?.why})`);
  ok(l61?.answer?.stash?.Torch === false && l61.answer.stash.Mushroom === 5 && l61.answer.gear?.u1 === 'unused', 'plan.jsonl answer keeps stash and gear', JSON.stringify(l61?.answer));
  ok(l60 && !('stash' in l60.answer) && !('gear' in l60.answer), 'plan.jsonl: an answer without stash / gear has no such keys (the old line)'); }
ok(fs.existsSync(path.join(T, 'logs', 'recall.jsonl')), 'recall.jsonl written in the given logs folder');
ok(logs.length > 0 && !before.realChanged(), 'without AI_BRIDGE_LOGS only the home logs/plan.jsonl receives plans');
ok(j1.usage?.input > 0 && j1.usage.input === (l1.calls || []).reduce((a, c) => a + (c.usage?.input || 0), 0) && l1.calls.every((c) => c.usage), `usage is the sum over the calls (${j1.usage?.input}), each call keeps its own (review 3)`);
ok(outText.includes('game graph'), 'the start line says where the game graph is (review 8)');
// slim report (wake.slim === true) gets the paragraph at the end of the memory section; any other report: the brief as it was
{ const js = JSON.parse((await post(rep(70, { wake: { slim: true } }))).text), jn = JSON.parse((await post(rep(70))).text), jf = JSON.parse((await post(rep(70, { wake: { slim: 'true' } }))).text);
  ok(js.answer?.why === 'slim-brief before-tail' && jn.answer?.why === 'plain-brief' && jf.answer?.why === 'plain-brief', `wake.slim true: the slim paragraph before the brief's last section; without it (or not the boolean true): none (${js.answer?.why} / ${jn.answer?.why} / ${jf.answer?.why})`); }
const jb = JSON.parse((await post(rep(50))).text);
ok(jb.answer?.why === 'index-brief index-turn', `memory index on: the brief and the turn have it (${jb.answer?.why})`);

child.kill();
// (a) recall only: the brief has neither the index nor its example keys (review 2)
fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({ port: PORT, aiPlayers: path.join(T, 'AIPlayers'), kgData: KG, memoryIndex: false, promptSelect: false, memSqlRead: 'off' }));
await new Promise((r) => setTimeout(r, 500));
const child2 = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], { env: { ...process.env, AI_BRIDGE_HOME: T, AI_BRIDGE_PORT: '  ', AI_BRIDGE_CONFIG: path.join(T, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), MEM_FRONT: '0', AI_BRIDGE_MEMBERS: 'claude', AI_BRIDGE_LOGS: path.join(T, 'logs2') }, stdio: ['ignore', 'pipe', 'pipe'] });
let out2 = ''; child2.stdout.on('data', (d) => (out2 += d)); child2.stderr.on('data', (d) => (out2 += d));
await new Promise((r) => { const t = setInterval(() => { if (out2.includes('listening')) { clearInterval(t); r(); } }, 50); setTimeout(() => { clearInterval(t); r(); }, 15000); });
ok(out2.includes(`listening on http://127.0.0.1:${PORT}`), 'blank AI_BRIDGE_PORT uses config.port');
const ja = JSON.parse((await post(rep(50))).text);
ok(ja.answer?.why === 'plain-brief no-index-turn' && ja.index_chars === 0, `memory index off: no index in the brief or the turn (${ja.answer?.why})`);
child2.kill();

// (b) P90_DEFAULT for anthropic-api (0 history) + lat ignores old way's log lines + detail_raw in plan.jsonl only
{
  const B3 = path.join(T, 'b3'), L3 = path.join(B3, 'logs'); fs.mkdirSync(L3, { recursive: true });
  // old log lines with cli:'claude' (huge 50s latency) must be ignored when claude switches to anthropic-api
  const oldLines = Array.from({ length: 10 }, () => JSON.stringify({ member: 'claude', cli: 'claude', ok: true, ms: 50000 })).join('\n') + '\n';
  fs.writeFileSync(path.join(L3, 'plan.jsonl'), oldLines);
  fs.writeFileSync(path.join(B3, 'config.json'), JSON.stringify({ port: -1, aiPlayers: path.join(T, 'AIPlayers'), kgData: KG, promptSelect: false, memSqlRead: 'off', characters: { claude: { way: 'anthropic-api' } } }));
  fs.writeFileSync(path.join(B3, 'fake.mjs'), `export default async (member, brief, turn, sec) => {
    if (turn.includes('보고 번호 91')) return { ok: false, text: '', ms: 5, detail: 'not logged in: test', detail_raw: 'raw-stack-91', model: 'm', effort: 'low' };
    return { ok: true, text: JSON.stringify({ decision: 'hold', for: { report: 90, goal_rev: 1 }, why: 'sec=' + sec }), ms: 5, detail: '', model: 'm', effort: 'low' };
  };`);
  const c3 = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], { env: { ...process.env, AI_BRIDGE_HOME: B3, AI_BRIDGE_PORT: '0', AI_BRIDGE_CONFIG: path.join(B3, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(B3, 'fake.mjs'), MEM_FRONT: '0', AI_BRIDGE_MEMBERS: 'claude', AI_BRIDGE_LOGS: L3 }, stdio: ['ignore', 'pipe', 'pipe'] });
  let o3 = ''; c3.stdout.on('data', (d) => (o3 += d)); c3.stderr.on('data', (d) => (o3 += d));
  const p3 = await new Promise((r) => { const t = setInterval(() => { const m = /listening on http:\/\/127\.0\.0\.1:(\d+)/.exec(o3); if (m) { clearInterval(t); r(+m[1]); } }, 50); setTimeout(() => { clearInterval(t); r(0); }, 15000); });
  const post3 = (b) => new Promise((resolve) => { const data = JSON.stringify(b); const q = http.request({ host: '127.0.0.1', port: p3, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json' } }, (res) => { let t = ''; res.on('data', (d) => (t += d)); res.on('end', () => resolve(JSON.parse(t))); }); q.on('error', () => resolve({})); q.end(data); });
  const r90 = p3 ? await post3(rep(90)) : {};
  const r91 = p3 ? await post3(rep(91)) : {};
  c3.kill();
  const sec90 = Number((r90.answer?.why || '').replace('sec=', ''));
  const pl3 = fs.readFileSync(path.join(L3, 'plan.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
  const l91 = pl3.find((l) => l.report_id === 91);
  // With p90=10 (anthropic-api default, ignoring old claude 50s rows): 120 - (10 + 10) = 100 -> capped at 90s; if 50s were read, room=60 -> s=60
  ok(r90.ok && r90.cli === 'anthropic-api' && Number.isInteger(sec90) && sec90 >= 80 && sec90 <= 90, `anthropic-api with 0 history uses P90_DEFAULT (10s) and ignores old way's lat rows (sec=${sec90}, cli=${r90.cli})`);
  ok(r91.error === 'login' && !('detail_raw' in r91) && l91?.detail_raw === 'raw-stack-91', 'detail_raw in plan.jsonl only (not in /v1/plan reply)');
}

// (c) start guards: broken secrets.dat stops cleanly even with parent env vars; Node 24 guard; codex_helpers console lines; createLlm never spreads cfg or sets proxy
{
  const cleanBaseEnv = () => {
    const e = { ...process.env };
    delete e.AI_BRIDGE_CONFIG;
    delete e.AI_BRIDGE_FAKE_CHAT;
    delete e.AI_BRIDGE_FAKE_ROLE_CHECK;
    return e;
  };
  const runStop = (env) => new Promise((resolve) => {
    const c = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], { env: { ...cleanBaseEnv(), ...env }, stdio: ['ignore', 'pipe', 'pipe'] });
    let s = ''; c.stdout.on('data', (d) => (s += d)); c.stderr.on('data', (d) => (s += d));
    const t = setTimeout(() => { c.kill(); resolve({ code: -1, out: s }); }, 10000);
    c.on('close', (code) => { clearTimeout(t); resolve({ code, out: s }); });
  });
  const badHome = path.join(T, 'bad-secrets'); fs.mkdirSync(badHome, { recursive: true });
  fs.writeFileSync(path.join(badHome, 'config.json'), JSON.stringify({ aiPlayers: path.join(T, 'AIPlayers'), kgData: KG }));
  fs.writeFileSync(path.join(badHome, 'secrets.dat'), 'not-valid-dpapi-base64!!!');
  // Verify isolation even when parent shell has AI_BRIDGE_CONFIG / AI_BRIDGE_FAKE_CHAT set
  const prevCfg = process.env.AI_BRIDGE_CONFIG, prevFake = process.env.AI_BRIDGE_FAKE_CHAT;
  process.env.AI_BRIDGE_CONFIG = path.join(T, 'config.json');
  process.env.AI_BRIDGE_FAKE_CHAT = path.join(T, 'fake.mjs');
  let rSec;
  try {
    rSec = await runStop({ AI_BRIDGE_HOME: badHome, AI_BRIDGE_LOGS: path.join(badHome, 'logs') });
  } finally {
    if (prevCfg === undefined) delete process.env.AI_BRIDGE_CONFIG; else process.env.AI_BRIDGE_CONFIG = prevCfg;
    if (prevFake === undefined) delete process.env.AI_BRIDGE_FAKE_CHAT; else process.env.AI_BRIDGE_FAKE_CHAT = prevFake;
  }
  ok(rSec.code !== 0 && /비밀값을 읽지 못함/.test(rSec.out), 'broken secrets.dat: stops with one-line error (isolated from parent AI_BRIDGE_CONFIG/FAKE_CHAT)', rSec.out.slice(0, 200));

  const { nodeProblem, formatCodexHelpers, httpGuard } = await import('../bridge.mjs');
  ok(/Node 24 이상/.test(nodeProblem('23.11.0') || '') && nodeProblem('24.0.0') === null, 'nodeProblem rejects Node 23 and accepts Node 24+');
  const hNormal = formatCodexHelpers({ event: 'codex_helpers', lock: 1, noLock: 5, warn: false });
  const hWarn = formatCodexHelpers({ event: 'codex_helpers', lock: 2, noLock: 1001, warn: true });
  ok(hNormal.length === 1 && /lock=1 noLock=5/.test(hNormal[0]) && hWarn.length === 2 && /1001개/.test(hWarn[1]), 'formatCodexHelpers formats start line and >1000 warning');
  ok(httpGuard({ method: 'GET', headers: { host: '127.0.0.1:8331' } }) === null
    && httpGuard({ method: 'POST', headers: { host: 'localhost:8331', 'content-type': 'application/json; charset=utf-8' } }) === null
    && httpGuard({ method: 'GET', headers: { host: 'evil.example:8331' } })?.status === 403
    && httpGuard({ method: 'GET', headers: { host: '127.0.0.1:0' } })?.status === 403
    && httpGuard({ method: 'GET', headers: { host: '127.0.0.1:99999' } })?.status === 403
    && httpGuard({ method: 'POST', headers: { host: '127.0.0.1:8331', origin: 'https://evil.example', 'content-type': 'application/json' } })?.status === 403
    && httpGuard({ method: 'GET', headers: { host: '127.0.0.1:8331', origin: '' } })?.status === 403
    && httpGuard({ method: 'POST', headers: { host: '127.0.0.1:8331', 'content-type': 'text/plain' } })?.status === 415,
    'httpGuard: allows local JSON, rejects bad Host/port (403), Origin including empty (403), non-JSON POST (415)');

  ok(resolvePort() === 8331 && resolvePort(' 0 ', -1) === 0 && resolvePort(' 9000 ', 8000) === 9000 && resolvePort('', 65535) === 65535, 'AI_BRIDGE_PORT including 0 overrides config.port, then default');
  const badConfig = path.join(T, 'bad-port.json');
  fs.writeFileSync(badConfig, JSON.stringify({ port: 0 }));
  const rBadConfig = await runStop({ AI_BRIDGE_HOME: T, AI_BRIDGE_PORT: '', AI_BRIDGE_CONFIG: badConfig, AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs') });
  ok(rBadConfig.code === 1 && rBadConfig.out.includes('ai-bridge: 잘못된 포트 값(config.port=0)'), 'invalid config.port: exits with status 1', rBadConfig.out.slice(0, 200));
  const rBadPort = await runStop({ AI_BRIDGE_HOME: T, AI_BRIDGE_PORT: 'notaport', AI_BRIDGE_CONFIG: path.join(T, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), AI_BRIDGE_LOGS: path.join(T, 'logs-port') });
  ok(rBadPort.code !== 0 && /잘못된 포트 값/.test(rBadPort.out), 'invalid AI_BRIDGE_PORT: stops cleanly with one line', rBadPort.out.slice(0, 200));

  // live bridge checks: httpGuard (403/415), Object.hasOwn ("constructor" -> 400), side_warnings (console + /v1/health), EADDRINUSE
  const B4 = path.join(T, 'b4'), L4 = path.join(B4, 'logs'); fs.mkdirSync(L4, { recursive: true });
  fs.writeFileSync(path.join(B4, 'config.json'), JSON.stringify({ aiPlayers: path.join(T, 'AIPlayers'), kgData: KG, promptSelect: true, memSqlRead: 'off' }));
  const c4 = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], { env: { ...process.env, AI_BRIDGE_HOME: B4, AI_BRIDGE_PORT: '0', AI_BRIDGE_CONFIG: path.join(B4, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), MEM_FRONT: '0', AI_BRIDGE_MEMBERS: 'claude', AI_BRIDGE_LOGS: L4 }, stdio: ['ignore', 'pipe', 'pipe'] });
  let o4 = ''; c4.stdout.on('data', (d) => (o4 += d)); c4.stderr.on('data', (d) => (o4 += d));
  const p4 = await new Promise((r) => { const t = setInterval(() => { const m = /listening on http:\/\/127\.0\.0\.1:(\d+)/.exec(o4); if (m) { clearInterval(t); r(+m[1]); } }, 50); setTimeout(() => { clearInterval(t); r(0); }, 15000); });
  const rawReq = (method, p, headers = {}, data = null) => new Promise((resolve) => {
    const q = http.request({ host: '127.0.0.1', port: p4, path: p, method, headers }, (res) => { let t = ''; res.on('data', (d) => (t += d)); res.on('end', () => resolve({ status: res.statusCode, j: JSON.parse(t || '{}') })); });
    q.on('error', () => resolve({ status: 0, j: {} }));
    if (data != null) q.end(data); else q.end();
  });
  const rOrig = await rawReq('POST', '/v1/plan', { 'Content-Type': 'application/json', Origin: 'https://evil.example' }, JSON.stringify(rep(95)));
  const rText = await rawReq('POST', '/v1/plan', { 'Content-Type': 'text/plain' }, JSON.stringify(rep(95)));
  const rHost = await rawReq('GET', '/v1/health', { Host: 'rebind.evil:8331' });
  const rProto = await rawReq('POST', '/v1/plan', { 'Content-Type': 'application/json' }, JSON.stringify({ ...rep(95), member: 'constructor' }));
  const rSide = await rawReq('POST', '/v1/plan', { 'Content-Type': 'application/json' }, JSON.stringify({ ...rep(96), gear_facts: { v: 99 }, vitals_facts: { v: 99 }, events_facts: { v: 99 }, world_facts: { v: 2, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [] }, cook: { has_output: false }, food: { hunger: 68 }, experience: { recent: [] } } }));
  const hSide = await rawReq('GET', '/v1/health');
  const rSideClear = await rawReq('POST', '/v1/plan', { 'Content-Type': 'application/json' }, JSON.stringify({ ...rep(97), vitals_facts: { v: 1, unix: 1, hp: { now: 100, max: 100, tile: [0, 0] }, can_recover_grave: false, fights: [], last_fight_downs: 0, downs: [], losses: [], open_requests: [] }, events_facts: { v: 2, chat: [] }, world_facts: { v: 5, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [], usable: {} }, cook: { has_output: false }, food: { hunger: 68 }, farm: { has_work: false }, experience: { recent: [] } } }));
  const hSideClear = await rawReq('GET', '/v1/health');
  const rDup = await runStop({ AI_BRIDGE_HOME: B4, AI_BRIDGE_PORT: String(p4), AI_BRIDGE_CONFIG: path.join(B4, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), MEM_FRONT: '0', AI_BRIDGE_MEMBERS: 'claude', AI_BRIDGE_LOGS: path.join(B4, 'logs-dup') });
  c4.kill();
  ok(rOrig.status === 403 && rText.status === 415 && rHost.status === 403, `live httpGuard: Origin=${rOrig.status} text/plain=${rText.status} badHost=${rHost.status}`);
  ok(rProto.status === 400 && rProto.j.error === 'unknown member', 'member "constructor": 400 unknown member (Object.hasOwn)');
  ok(rSide.status === 200 && o4.includes('모드와 브리지 판이 어긋남')
    && (hSide.j.side_warnings || []).some((w) => w.includes('gear_facts v 99'))
    && (hSide.j.side_warnings || []).some((w) => w.includes('vitals_facts v 99'))
    && (hSide.j.side_warnings || []).some((w) => w.includes('events_facts v 99'))
    && (hSide.j.side_warnings || []).some((w) => w.includes('world_facts v 2 (reads v 5)'))
    && rSideClear.status === 200 && !(hSideClear.j.side_warnings || []).some((w) => w.includes('vitals_facts'))
    && !(hSideClear.j.side_warnings || []).some((w) => w.includes('events_facts'))
    && !(hSideClear.j.side_warnings || []).some((w) => w.includes('world_facts')),
    'mismatched side facts: warns on console and exposes/clears gear_facts, vitals_facts, events_facts and world_facts in /v1/health side_warnings', JSON.stringify({ hSide: hSide.j.side_warnings, hSideClear: hSideClear.j.side_warnings }));
  ok(rDup.code !== 0 && /이미 사용 중/.test(rDup.out), 'duplicate port (EADDRINUSE): stops cleanly with one-line message', rDup.out.slice(0, 200));

  // D7: signal abort propagates to front.run (askQueries) and roleCheck.run
  const { createFront } = await import('../front.mjs');
  const { createRoleCheck } = await import('../role-check.mjs');
  const { createMemoryOpener } = await import('../memory.mjs');
  let frontSig = null, roleSig = null;
  const fAb = createFront({ cfg: { memFront: true }, members: { claude: { name: 'Claude' } }, readKey: false, gate: async () => ({ ok: true, pPast: 0.9, pGame: 0.9 }), call: async (_s, _t, _ms, o) => { frontSig = o?.signal || null; return { ok: false, text: '', ms: 1, err: 'aborted' }; } });
  const acF = new AbortController();
  const realCtx = createMemoryOpener(() => null)({ root: path.join(T, 'AIPlayers'), world: W, member: 'claude', game: null, report: { wake: { trigger: 'host_said' }, state: { body: { me: { tile: '-70,121' } } } } });
  await fAb.run({
    member: 'claude', name: 'Claude', world: W, reportId: 1, ctx: realCtx,
    report: { wake: { trigger: 'host_said' }, timeline: [], state: { work: { host_orders: [{ id: 1, text: '어제 그 상자 어디야?', state: '받음', active: true }] } } },
    goalFacts: { v: 6, now: null, last: null, stopped: null, plan_now: null, recent_first: null, last_decision: null, plan: [], latest_order_id: 1, orders: [{ id: 1, state: '받음', text: '어제 그 상자 어디야?', is_cmd: false, ago_s: 0, unix: 0, goal: null }], shown_fail_refs: [] },
    eventsFacts: { v: 2, chat: [] },
    signal: acF.signal,
  });
  const rcAb = createRoleCheck({ lasting: { fresh: () => [{ kind: 'standing', text: '테스트 규칙' }] }, cfg: { on: true }, call: async (_s, _t, _ms, o) => { roleSig = o?.signal || null; return { ok: true, text: '[{"i":1,"verdict":"가능"}]', ms: 1, err: '' }; }, on: () => true });
  const acR = new AbortController();
  await rcAb.run({ loop: { answer: { standing: ['테스트 규칙'] }, calls: [] }, chat: async () => ({}), baseTurn: '', recvAt: Date.now(), deadlineMs: 120000, signal: acR.signal, member: 'claude', name: 'Claude', world: W, report: {} });
  const acPre = new AbortController(); acPre.abort();
  let calledPre = false;
  const rcPre = createRoleCheck({ lasting: { fresh: () => [{ kind: 'standing', text: '테스트 규칙' }] }, cfg: { on: true }, call: async () => { calledPre = true; return { ok: true, text: '[]', ms: 1, err: '' }; }, on: () => true });
  const loopPre = { answer: { standing: ['테스트 규칙'] }, calls: [] };
  await rcPre.run({ loop: loopPre, chat: async () => ({}), baseTurn: '', recvAt: Date.now(), deadlineMs: 120000, signal: acPre.signal, member: 'claude', name: 'Claude', world: W, report: {} });
  ok(frontSig === acF.signal && roleSig === acR.signal && !calledPre && loopPre.error === 'aborted', 'signal forwarded to front.run and roleCheck.run, and pre-aborted signal stops roleCheck before call', JSON.stringify({ front: frontSig === acF.signal, role: roleSig === acR.signal, calledPre, err: loopPre.error }));

  const bSrc = fs.readFileSync(path.join(HERE, '..', 'bridge.mjs'), 'utf8');
  const llmCall = (bSrc.match(/createLlm\(\{[^}]*\}\)/) || [''])[0];
  ok(!!llmCall && !/\.\.\.cfg\b|\bproxy\b/.test(llmCall) && /Node 24 이상/.test(bSrc), `bridge.mjs createLlm has no proxy / ...cfg spread and checks Node 24 (${llmCall})`);
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
