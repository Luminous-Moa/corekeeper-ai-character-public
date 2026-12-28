// POST /v1/judge with a fake CLI (기지범위LLM S3; judge.mjs): the request and reply shape, the turn = the mod's text unchanged
// and a system line that repeats nothing of the Core brief, images passed on, bad requests, busy per world, the time limit,
// CLI failures, bad answers, a closed connection (late answer) and the health's busy key. No real CLI, no game.
// Run: node test/judge.test.mjs   (bridge.mjs on port 8396 with a temp config and AI_BRIDGE_LOGS in a temp folder)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import http from 'node:http';
import net from 'node:net';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { JUDGE_SYS, JUDGE_SYS_BASE_PLAN_TOOLS, JUDGE_TIMEOUT_SEC, JUDGE_MIN_TIMEOUT_SEC, MAP_TEXT_MAX, oneObject, checkRequest, judgeCfg, resolveTimeoutSec, normUsage, checkJudgeEffort } from '../judge.mjs';
import { runBench, parseArgs as parseBenchArgs, defaultToolExe, ARMS } from '../baseplan-bench.mjs';
import { makeTable } from '../llm/table.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const KG = process.env.KG_DATA || path.resolve(HERE, '..', '..', 'knowledge', 'data');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'bridge-judge-'));
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
const SEEN = path.join(T, 'seen.jsonl');
fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({ aiPlayers: path.join(T, 'AIPlayers'), kgData: KG, promptSelect: false, judgeTimeoutSec: 2 }));
fs.writeFileSync(path.join(T, 'fake.mjs'), `
import fs from 'node:fs';
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
export default async function (member, brief, turn, opts = {}) {
  fs.appendFileSync(${JSON.stringify(SEEN)}, JSON.stringify({ member, brief, turn, sec: opts.timeoutSec, tag: opts.tag || null, effort: opts.effort || null, turnPrefix: opts.turnPrefix || '', cacheKeyHint: opts.cacheKeyHint || '', noSeed: !!opts.noSeed }) + '\\n');
  const tag = (turn.match(/CASE:(\\w+)/) || [])[1] || 'ok';
  const j = (text, extraUsage = {}) => ({ ok: true, text, ms: 15, detail: '', model: 'fake-model', usage: { input: brief.length + (opts.turnPrefix || '').length + turn.length, output: text.length, ...extraUsage } });
  const review = (turn.match(/case=review-([a-z]+)/) || [])[1];
  if (review) {
    const plan = {
      zones: [{ id: 'work', kind: 'craft', rects: [[1,2,5,5]] }],
      rows: [{ zone: 'work', kind: 'make', from: [1,3], to: [3,3], front: 'S' }],
      why: 'simulate_plan',
    };
    const answer = obj => j(JSON.stringify(obj));
    const commit = () => answer({ action: 'commit', why: '검토 후 확정' });
    const inspected = turn.includes('find_sites: fake ok');
    const checked = turn.includes('simulate_plan: committable=true');
    const refused = turn.includes('simulate_plan: committable=false');
    if (review === 'late') {
      if (turn.includes('committable=false')) return answer(plan);
      await sleep(1500);
      return answer({ zones: [], rows: [] });
    }
    if (refused) return review === 'fix' ? answer(plan) : commit();
    if (checked) {
      if (review === 'stale') return answer({ tool: 'simulate_plan', args: {} });
      if (review === 'revise') plan.rows[0].to = [4,3];
      if (review === 'explain') plan.why = '설명만 바꿨다';
      if (['revise', 'explain', 'manual'].includes(review)) return answer(plan);
      return commit();
    }
    if (review === 'manual') return answer({ action: 'tools', calls: [{ name: 'simulate_plan', args: { draft: plan } }] });
    if (review === 'lookup' && !inspected) return answer({ tool: 'find_sites', args: { kind: 'row' } });
    if (review === 'fix' || review === 'failed') return answer({ zones: [], rows: [] });
    return answer(plan);
  }
  if (tag === 'usage_full') return j('{"action":"commit","why":"ok"}', { cached: 120, cache_write: 30, cost_usd: 0.0123 });
  if (tag === 'slow') { await sleep(6500); return j('{"base":["A"]}'); }
  if (tag === 'held') { await sleep(1500); return j('{"base":["A"],"why":"held"}'); }
  if (tag === 'fail') return { ok: false, text: '', ms: 5, detail: 'exit=1 something broke', detail_raw: 'stderr raw detail' };
  if (tag === 'clitimeout') return { ok: false, text: '', ms: 5, detail: 'exit=-2 (timeout) ' };
  if (tag === 'bad') return j('기지는 A와 B입니다.');
  if (tag === 'two') return j('{"base":["A"]} 아니, {"base":["B"]}');
  if (tag === 'long') return j('생각: ' + '가'.repeat(4100) + ' {"base":["A","B"],"why":"방과 창고"}');   // review-s3 probe #0 (4137 chars)
  if (tag === 'huge') return j('x'.repeat(70000) + '{"base":["A"]}');
  if (tag === 'killed') { await sleep(800); return { ok: false, text: '', ms: 800, detail: 'exit=1 ' }; }
  if (/보고 번호 77/.test(turn)) { await sleep(1500); return j('{"decision":"hold","for":{"report":77,"goal_rev":1}}'); }
  return j('\`\`\`json\\n{"base":["A","3"],"unsure":["B"],"why":"방과 창고"}\\n\`\`\`');
}`);

const PORT = await new Promise((res, rej) => { const s = net.createServer(); s.unref(); s.on('error', rej); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => res(p)); }); });
const REAL = path.join(HERE, '..', 'logs', 'judge.jsonl');
const sizeOf = (f) => { try { return fs.statSync(f).size; } catch { return -1; } };
const realBefore = sizeOf(REAL);
const child = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], {
  env: { ...process.env, AI_BRIDGE_HOME: T, AI_BRIDGE_PORT: String(PORT), AI_BRIDGE_CONFIG: path.join(T, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), AI_BRIDGE_MEMBERS: 'claude', AI_BRIDGE_LOGS: path.join(T, 'logs') },
  stdio: ['ignore', 'pipe', 'pipe'],
});
let outText = '';
child.stdout.on('data', (d) => (outText += d)); child.stderr.on('data', (d) => (outText += d));
await new Promise((r) => { const t = setInterval(() => { if (outText.includes('listening')) { clearInterval(t); r(); } }, 50); setTimeout(() => { clearInterval(t); r(); }, 20000); });
ok(outText.includes('listening'), 'bridge started with the fake CLI', outText.slice(0, 400));

function req(method, p, body, { abortAfterMs } = {}) {
  return new Promise((resolve) => {
    const data = body === undefined ? null : Buffer.from(JSON.stringify(body), 'utf8');
    const r = http.request({ host: '127.0.0.1', port: PORT, path: p, method, headers: data ? { 'Content-Type': 'application/json', 'Content-Length': data.length } : {} }, (res) => {
      const parts = []; res.on('data', (d) => parts.push(d)); res.on('end', () => { const t = Buffer.concat(parts).toString('utf8'); let j = null; try { j = JSON.parse(t); } catch { } resolve({ status: res.statusCode, j, text: t }); });
    });
    r.on('error', () => resolve({ status: 0, j: null, text: '' }));
    if (abortAfterMs) setTimeout(() => r.destroy(), abortAfterMs);
    r.end(data);
  });
}
const W1 = 'a'.repeat(32), W2 = 'c'.repeat(32);
const MAP = '너는 Core Keeper 월드에서 호스트(사람 플레이어)가 쌓은 기지의 범위를 정한다.\n[구역] …\nA: 49칸 x-3..3 y-3..3 · @기지 지점\n';
const body = (extra = {}) => ({ member: 'claude', world: W1, kind: 'base_area', base: { id: 'base', x: -80, y: 33 }, map_text: MAP, map_hash: '0123456789abcdef', prompt_rev: 3, host_notes: ['동쪽 창고도 기지'], ...extra });
const seen = () => fs.existsSync(SEEN) ? fs.readFileSync(SEEN, 'utf8').trim().split('\n').filter(Boolean).map((l) => JSON.parse(l)) : [];

// 1. the shape: echo of kind/world/base/map_hash/prompt_rev, answer = the one JSON object, raw kept
const r1 = await req('POST', '/v1/judge', body());
const s1 = seen().pop();
ok(r1.status === 200 && r1.j.ok && r1.j.error === null && JSON.stringify(r1.j.answer) === JSON.stringify({ base: ['A', '3'], unsure: ['B'], why: '방과 창고' }) && r1.j.raw.includes('```json'),
  `answer read from a fenced reply, raw kept (${r1.text.slice(0, 160)})`);
ok(r1.j.kind === 'base_area' && r1.j.world === W1 && r1.j.base.x === -80 && r1.j.base.y === 33 && r1.j.base.id === 'base' && r1.j.map_hash === '0123456789abcdef' && r1.j.prompt_rev === 3 && r1.j.member === 'claude' && typeof r1.j.ms === 'number',
  'the reply carries back kind, world, base, map_hash, prompt_rev (late answers can be dropped by the mod)');
ok(s1 && s1.turn === MAP && s1.brief === JUDGE_SYS && s1.sec === 2 && s1.tag === 'judge:claude' && s1.effort === 'low' && !('images' in r1.j),
  'the turn is map_text byte for byte, the system prompt is JUDGE_SYS only, tag is judge:<member>, effort from table, no images key');
ok(!/기지의 범위|구역|JSON|base/.test(JUDGE_SYS) && JUDGE_SYS.length < 80 && JUDGE_TIMEOUT_SEC === 150,
  `JUDGE_SYS repeats nothing of the Core brief (no task, no answer form): "${JUDGE_SYS}"; the default limit is 150 s`);
ok(!fs.existsSync(path.join(HERE, '..', 'judge-brief.md')), 'no judge-brief.md: the brief lives in Core only (HEAD 결정)');

// 3. bad requests
const bads = [
  ['no map_hash', body({ map_hash: undefined })], ['prompt_rev not an integer', body({ prompt_rev: '3' })], ['bad world', body({ world: 'busy' })],
  ['wrong kind', body({ kind: 'plan' })], ['no map_text', body({ map_text: ' ' })], ['base without y', body({ base: { x: 1 } })],
];
let badOk = true; const badSeen = [];
for (const [name, b] of bads) { const r = await req('POST', '/v1/judge', b); badSeen.push(`${name}:${r.status}`); if (r.status !== 400 || r.j?.error !== 'bad request') badOk = false; }
const ru = await req('POST', '/v1/judge', body({ member: 'nobody' }));
ok(badOk && ru.status === 400 && ru.j.error === 'unknown member' && checkRequest(body()) === null, `bad requests → 400 (${badSeen.join(', ')}), unknown member → 400`);

// 3b. 기지 설계 ①단계 B0: the kinds base_plan and farm_plan — taken, the text sent as it is, the kind echoed back; any other kind 400
const rPlanKind = await req('POST', '/v1/judge', body({ kind: 'base_plan', map_text: MAP + '[기지 설계]', prompt_rev: 1 }));
const sPlanKind = seen().pop();
const rFarmKind = await req('POST', '/v1/judge', body({ kind: 'farm_plan', map_text: '[밭 계획] HeartBerrySeed ×14', map_hash: 'farmfacts0000001', prompt_rev: 1 }));
const sFarmKind = seen().pop();
ok(rPlanKind.status === 200 && rPlanKind.j.ok && rPlanKind.j.kind === 'base_plan' && rPlanKind.j.prompt_rev === 1 && sPlanKind.turn === MAP + '[기지 설계]' && sPlanKind.brief === JUDGE_SYS
   && rFarmKind.status === 200 && rFarmKind.j.ok && rFarmKind.j.kind === 'farm_plan' && rFarmKind.j.map_hash === 'farmfacts0000001' && sFarmKind.turn === '[밭 계획] HeartBerrySeed ×14',
  'B0: kind base_plan and farm_plan are taken (the text sent unchanged, kind · map_hash · prompt_rev echoed)');
const otherKinds = [];
for (const k of ['plan', 'base_plans', 'farm', 'BASE_PLAN', '', null]) { const r = await req('POST', '/v1/judge', body({ kind: k })); otherKinds.push(`${k}:${r.status}`); if (r.status !== 400 || r.j?.error !== 'bad request' || !/kind must be one of base_area, base_plan, farm_plan/.test(r.j?.detail || '')) badOk = false; }
ok(badOk && checkRequest(body({ kind: 'base_plan' })) === null && checkRequest(body({ kind: 'farm_plan' })) === null, `B0: an unknown kind is still 400 (${otherKinds.join(', ')})`);

// 4. busy per world: a second judgement of the same world → 409; another world runs beside it; health shows the key
const pSlow = req('POST', '/v1/judge', body({ map_text: MAP + 'CASE:held' }));
await sleep(300);
const h = await req('GET', '/v1/health');
const rBusy = await req('POST', '/v1/judge', body());
const rOther = await req('POST', '/v1/judge', body({ world: W2 }));
const rHeld = await pSlow;
const rAfter = await req('POST', '/v1/judge', body());
ok(h.j.busy.includes(`judge:${W1}`) && !h.j.busy.includes('claude') && rBusy.status === 409 && rBusy.j.error === 'busy' && rOther.status === 200 && rOther.j.ok && rHeld.j.ok && rHeld.j.answer.why === 'held' && rAfter.j.ok,
  `one judgement per world (409 busy for ${W1.slice(0, 4)}…, ${W2.slice(0, 4)}… ran beside it), the busy key is judge:<world> and not the member's plan key`);
// B0 (design 3.1, S4 6.8): the busy key has no kind — a base_plan or farm_plan of a world where a base_area runs is 409 too
const pHeldK = req('POST', '/v1/judge', body({ map_text: MAP + 'CASE:held' }));
await sleep(300);
const rBusyPlan = await req('POST', '/v1/judge', body({ kind: 'base_plan' }));
const rBusyFarm = await req('POST', '/v1/judge', body({ kind: 'farm_plan' }));
await pHeldK;
ok(rBusyPlan.status === 409 && rBusyFarm.status === 409 && h.j.busy.every((k) => !/base_plan|farm_plan|base_area/.test(k)), 'B0: one judgement per world whatever the kind (base_plan, farm_plan beside a base_area → 409), no kind in the busy key');
// a plan of the same member is not blocked by a judgement (different keys)
const pHeld2 = req('POST', '/v1/judge', body({ map_text: MAP + 'CASE:held' }));
await sleep(300);
const rPlan = await req('POST', '/v1/plan', { member: 'claude', world: W1, report_id: 1, goal_rev: 1, report: { wake: { trigger: 'goal_done' }, state: { body: { me: { hp: '1/1', tile: '0,0' } } } } });
await pHeld2;
ok(rPlan.status === 200 && rPlan.j && rPlan.j.error !== 'busy', `a /v1/plan of the same member during a judgement is not 409 busy (status ${rPlan.status}, error ${rPlan.j?.error})`);

// 5. the time limit: the fake answers after 6.5 s, the limit is 2 s (+3 s grace) → timeout; the world is free again at once
const t0 = Date.now();
const rSlow = await req('POST', '/v1/judge', body({ map_text: MAP + 'CASE:slow' }));
const tookMs = Date.now() - t0;
const rFree = await req('POST', '/v1/judge', body());
ok(rSlow.status === 200 && !rSlow.j.ok && rSlow.j.error === 'timeout' && rSlow.j.answer === null && tookMs < 6300 && rFree.j.ok,
  `over the limit → error timeout after ${tookMs} ms (the fake would take 6.5 s), the world free again`);

// 6. CLI failures and bad answers
const rFail = await req('POST', '/v1/judge', body({ map_text: MAP + 'CASE:fail' }));
const rCt = await req('POST', '/v1/judge', body({ map_text: MAP + 'CASE:clitimeout' }));
const rBad = await req('POST', '/v1/judge', body({ map_text: MAP + 'CASE:bad' }));
const rTwo = await req('POST', '/v1/judge', body({ map_text: MAP + 'CASE:two' }));
ok(rFail.j.error === 'spawn' && rCt.j.error === 'timeout' && !rFail.j.ok && !rCt.j.ok && !('detail_raw' in rFail.j), `a CLI failure → its error word (spawn, timeout) as in /v1/plan, no detail_raw in reply`);
ok(rBad.status === 200 && rBad.j.error === 'parse' && rBad.j.answer === null && rBad.j.raw === '기지는 A와 B입니다.' && rBad.j.detail === 'JSON 객체가 아님' && rTwo.j.error === 'parse' && rTwo.j.detail === 'JSON 객체가 둘 이상',
  'a bad answer → error parse with raw kept (the mod reads raw with AIBaseAreaRules.Check: a second ask)');

// 7. a closed connection (the mod gave up): the call is not killed, the result is logged gone and dropped; the world stays busy
//    until it ends; the next request (a new map) gets its own map_hash back
const gone = await req('POST', '/v1/judge', body({ map_text: MAP + 'CASE:held' }), { abortAfterMs: 200 });
await sleep(300);
const rDuring = await req('POST', '/v1/judge', body({ map_hash: 'fedcba9876543210' }));
await sleep(1600);
const rNew = await req('POST', '/v1/judge', body({ map_hash: 'fedcba9876543210', base: { id: 'base', x: -70, y: 30 } }));
const jl = fs.readFileSync(path.join(T, 'logs', 'judge.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
const goneLine = jl.find((l) => l.gone === true);
ok(gone.status === 0 && rDuring.status === 409 && goneLine && goneLine.ok && goneLine.map_hash === '0123456789abcdef' && rNew.j.ok && rNew.j.map_hash === 'fedcba9876543210' && rNew.j.base.x === -70,
  `a closed connection: logged gone (map ${goneLine?.map_hash}), the world busy until it ended (409), then the new map's answer carries its own map_hash`);

// 8. the log line and the real logs untouched
ok(jl.every((l) => l.t && ['base_area', 'base_plan', 'farm_plan'].includes(l.kind)) && jl.some((l) => l.kind === 'base_plan') && jl.some((l) => l.kind === 'farm_plan') &&jl.some((l) => Array.isArray(l.host_notes) && l.host_notes[0] === '동쪽 창고도 기지') && jl.some((l) => l.error === 'busy'), `logs/judge.jsonl: one line per request (${jl.length}), host notes kept`);
ok(sizeOf(REAL) === realBefore, 'the real logs/judge.jsonl is not written (AI_BRIDGE_LOGS)');

// 10. 검수 S3 반영 중간 1: raw is never cut (the mod reads it again) — a 4137-char answer comes back whole; over RAW_LIMIT → too_long
const rLong = await req('POST', '/v1/judge', body({ map_text: MAP + 'CASE:long' }));
const rHuge = await req('POST', '/v1/judge', body({ map_text: MAP + 'CASE:huge' }));
const jl2 = fs.readFileSync(path.join(T, 'logs', 'judge.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
const longLine = jl2.find((l) => l.answer_chars === 4137);
ok(rLong.j.ok && rLong.j.raw.length === 4137 && rLong.j.raw.endsWith('"why":"방과 창고"}') && rLong.j.answer.base.join() === 'A,B' && longLine && longLine.raw.length === 4000 && longLine.raw_cut === true,
  `a 4137-char answer: raw whole (${rLong.j.raw.length}), only the log line cut (${longLine?.raw.length})`);
ok(!rHuge.j.ok && rHuge.j.error === 'too_long' && rHuge.j.raw === '' && /70014 chars > 65536/.test(rHuge.j.detail), `over RAW_LIMIT (64 KB) → ok false, too_long (${rHuge.j.detail})`);

// 11. detail_raw goes to judge.jsonl only; a failed judge call beside a plan stays spawn (judge:<member> is never cancelled by /v1/plan)
const pPlan = req('POST', '/v1/plan', { member: 'claude', world: W1, report_id: 77, goal_rev: 1, report: { wake: { trigger: 'goal_done' }, state: { body: { me: { hp: '1/1', tile: '0,0' } } } } });
await sleep(200);
const rKilled = await req('POST', '/v1/judge', body({ map_text: MAP + 'CASE:killed' }));
await pPlan;
const failLine = jl2.find((l) => l.error === 'spawn' && l.detail_raw);
ok(rKilled.j.error === 'spawn' && !rKilled.j.ok && failLine?.detail_raw === 'stderr raw detail',
  `failed call beside a plan stays spawn (${rKilled.j.error}); detail_raw logged in judge.jsonl (${failLine?.detail_raw})`);

// 9. oneObject (the same rule as Core AIBaseAreaRules.Object; judge-run.test.mjs compares it with the C# reading)
const oo = (s) => { const r = oneObject(s); return r.obj ? 'obj' : r.why; };
ok(oo('{"base":["A"]}') === 'obj' && oo('x {A} y {"base":["A"]}') === 'obj' && oo('{"a":1} {"b":2}') === 'JSON 객체가 둘 이상' && oo('{"base":["A"] "u":[]}') === 'JSON 문법이 틀림'
   && oo('그냥') === 'JSON 객체가 아님' && oo('') === '빈 답' && oo('{"why":"탭\there"}') === 'obj' && oo('{"w":"} 하나"}') === 'obj',
  'oneObject: one whole object read; two, broken, none, empty refused; a tab in a string and a brace in a string read');

// 10. judgeCfg & checkJudgeEffort: base_plan high · 240 s, other kinds take the table's effort
const tbl = makeTable({});
const bcfg = { judgeEffort: { base_plan: 'high' }, judgeTimeoutSecByKind: { base_plan: 240 } };
const jp = judgeCfg('base_plan', 'claude', bcfg, tbl), ja = judgeCfg('base_area', 'claude', bcfg, tbl), jf = judgeCfg('farm_plan', 'gpt', bcfg, tbl), jn = judgeCfg('base_plan', 'claude', {});
const bridgeSrc = fs.readFileSync(path.join(HERE, '..', 'bridge.mjs'), 'utf8');
const jlog = jl;
let badEfErr = '';
try { checkJudgeEffort({ judgeEffort: { base_plan: 'max' } }, tbl); } catch (e) { badEfErr = e.message; }
ok(jp.effort === 'high' && jp.timeoutSec === 240 && ja.effort === 'low' && ja.timeoutSec === JUDGE_TIMEOUT_SEC && jf.effort === 'low' && jn.timeoutSec === JUDGE_TIMEOUT_SEC && jn.effort === null
   && bridgeSrc.includes("judgeEffort: { base_plan: 'high' },") && bridgeSrc.includes("judgeTimeoutSecByKind: { base_plan: 240 },")
   && jlog.some((l) => l.kind === 'base_plan' && l.effort === 'high') && /judgeEffort\.base_plan.*codex-cli/.test(badEfErr),
  `judgeCfg & checkJudgeEffort: base_plan high · 240 s, others table effort · 150 s; bad effort on codex-cli caught (${jp.effort}/${jp.timeoutSec} ${ja.effort}/${ja.timeoutSec} | ${badEfErr})`);

// 11. D4 cliErr uses LLM error word directly; D10 member "constructor" rejected (400)
const { cliErr } = await import('../protocol.mjs');
const rProtoJ = await req('POST', '/v1/judge', body({ member: 'constructor' }));
ok(cliErr('server error: Anthropic API 오류(529)', 'server') === 'server'
  && cliErr('refusal: blocked', 'refusal') === 'refusal'
  && cliErr('empty: blank', 'empty') === 'empty'
  && cliErr('not logged in: fallback') === 'login'
  && rProtoJ.status === 400 && rProtoJ.j?.error === 'unknown member',
  `cliErr keeps LLM error words (server/refusal/empty) and /v1/judge rejects "constructor" (${rProtoJ.status})`);

// 12. M0+M1a: prefix_text, timeout_sec clamping, system_mode ("base_plan_tools"), noSeed, normalized usage + ms
{
  const pref = '[불변 접두부] 지도 스냅샷\n' + 'A'.repeat(200);
  const rTools = await req('POST', '/v1/judge', body({
    kind: 'base_plan',
    prefix_text: pref,
    map_text: '라운드 2 [도구 결과] CASE:usage_full',
    map_hash: 'hash_tools_001',
    timeout_sec: 45,
    system_mode: 'base_plan_tools',
  }));
  const sTools = seen().pop();
  const jl3 = fs.readFileSync(path.join(T, 'logs', 'judge.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
  const logTools = jl3.find((l) => l.map_hash === 'hash_tools_001');
  ok(rTools.status === 200 && rTools.j.ok && rTools.j.answer?.action === 'commit'
    && sTools.brief === JUDGE_SYS_BASE_PLAN_TOOLS && !JUDGE_SYS_BASE_PLAN_TOOLS.includes('도구를 쓰지 말고')
    && sTools.turnPrefix === pref && sTools.cacheKeyHint === 'hash_tools_001' && sTools.noSeed === true && sTools.sec === 45
    && rTools.j.prompt_chars === JUDGE_SYS_BASE_PLAN_TOOLS.length + pref.length + '라운드 2 [도구 결과] CASE:usage_full'.length,
    'M0+M1a: prefix_text, system_mode=base_plan_tools, timeout_sec=45, cacheKeyHint, noSeed forwarded cleanly');
  ok(rTools.j.usage && rTools.j.usage.input > 0 && rTools.j.usage.output > 0 && rTools.j.usage.cached === 120 && rTools.j.usage.cache_write === 30 && rTools.j.usage.cost_usd === 0.0123
    && typeof rTools.j.ms === 'number'
    && logTools && logTools.usage?.cached === 120 && logTools.usage?.cache_write === 30 && logTools.usage?.cost_usd === 0.0123
    && typeof logTools.ms === 'number' && logTools.prefix_chars === pref.length && logTools.system_mode === 'base_plan_tools' && logTools.timeout_sec === 45,
    'M0+M1a: usage (input/output/cached/cache_write/cost_usd) and ms present in both HTTP reply and judge.jsonl');

  // timeout_sec clamping: min 10, max judgeTimeoutSecByKind[kind] (base_plan=240)
  const rClampLow = await req('POST', '/v1/judge', body({ kind: 'base_plan', timeout_sec: 3, map_hash: 'clamp_low' }));
  const sClampLow = seen().pop();
  const rClampHigh = await req('POST', '/v1/judge', body({ kind: 'base_plan', timeout_sec: 999, map_hash: 'clamp_high' }));
  const sClampHigh = seen().pop();
  ok(rClampLow.status === 200 && sClampLow.sec === JUDGE_MIN_TIMEOUT_SEC && rClampHigh.status === 200 && sClampHigh.sec === 240
    && resolveTimeoutSec(undefined, 150) === 150 && resolveTimeoutSec(5, 240) === 10 && resolveTimeoutSec(300, 240) === 240 && resolveTimeoutSec(75, 240) === 75,
    `M0+M1a: timeout_sec clamped to [10, max] (3->${sClampLow.sec}, 999->${sClampHigh.sec})`);

  // default system_mode and omitted optional fields keep backward compatibility
  const rDef = await req('POST', '/v1/judge', body({ kind: 'base_plan', system_mode: 'default', map_hash: 'def_mode' }));
  const sDef = seen().pop();
  ok(rDef.status === 200 && sDef.brief === JUDGE_SYS && sDef.turnPrefix === '' && sDef.sec === 240 && rDef.j.usage?.cached === 0 && rDef.j.usage?.cost_usd === null
    && normUsage(null) === null,
    'M0+M1a: system_mode=default / omitted prefix_text & timeout_sec keep legacy JUDGE_SYS and defaults');

  // validation errors for new optional fields
  const optBads = [
    ['prefix_text not string', body({ prefix_text: 123 })],
    ['prefix + map_text over max', body({ prefix_text: 'p'.repeat(MAP_TEXT_MAX - 10), map_text: 'm'.repeat(20) })],
    ['timeout_sec 0', body({ timeout_sec: 0 })],
    ['timeout_sec negative', body({ timeout_sec: -5 })],
    ['timeout_sec float', body({ timeout_sec: 12.5 })],
    ['timeout_sec string', body({ timeout_sec: '30' })],
    ['bad system_mode', body({ system_mode: 'tools' })],
  ];
  const optRes = [];
  let optBadOk = true;
  for (const [name, b] of optBads) {
    const r = await req('POST', '/v1/judge', b);
    optRes.push(`${name}:${r.status}`);
    if (r.status !== 400 || r.j?.error !== 'bad request') optBadOk = false;
  }
  ok(optBadOk, `M0+M1a: invalid optional fields rejected with 400 (${optRes.join(', ')})`);
}

// 13. M1a: baseplan-bench.mjs 4-arm dry-run (--fake --fake-tool) through real bridge.mjs /v1/judge
{
  const benchCases = path.join(T, 'bench-cases', 'syn-bench');
  const benchOut = path.join(T, 'bench-out');
  fs.mkdirSync(benchCases, { recursive: true });
  fs.writeFileSync(path.join(benchCases, 'case.json'), JSON.stringify({ kind: 'base_plan' }));
  const benchConfig = path.join(T, 'config.json');
  const parsed = parseBenchArgs(['--cases', benchCases, '--arms', ARMS.join(','), '--config', benchConfig, '--fake', '--fake-tool', '--out', benchOut, '--seed', 'testseed']);
  const res = await runBench(['--cases', benchCases, '--arms', ARMS.join(','), '--members', 'claude', '--reps', '1', '--config', benchConfig, '--fake', '--fake-tool', '--out', benchOut, '--seed', 'testseed']);
  const md = fs.readFileSync(path.join(benchOut, 'summary.md'), 'utf8');
  const blindKey = JSON.parse(fs.readFileSync(path.join(benchOut, 'blind-key.json'), 'utf8'));
  const blindManifestRaw = fs.readFileSync(path.join(benchOut, 'blind-render-manifest.json'), 'utf8');
  const blindManifest = JSON.parse(blindManifestRaw);
  const byArm = res.summary.by_arm;
  ok(parsed.arms.length === 4 && res.runs.length === 4
    && byArm.baseline?.strict === 1 && byArm.baseline?.mean_rounds === 1
    && byArm.precomputed?.strict === 1 && byArm.precomputed?.mean_rounds === 2
    && byArm.combined?.strict === 1 && byArm.combined?.mean_rounds === 2 && byArm.combined?.committed === 1 && byArm.combined?.usage.cached > 0
    && byArm.pure?.strict === 1 && byArm.pure?.mean_rounds === 3 && byArm.pure?.committed === 1 && byArm.pure?.usage.cached > 0
    && md.includes('## Overall by Arm') && md.includes('## Blind PNG Evaluation Index')
    && blindKey.entries.length === 4 && !fs.existsSync(path.join(benchOut, 'blind-map.json'))
    && blindManifest.entries.length === 4
    && blindManifest.entries.every((e) => !('arm' in e) && !('member' in e) && !('rep' in e)
      && /^B\d{3}$/.test(e.blind_id)
      && /^blind-inputs\/.+_B\d{3}\.raw\.txt$/.test(e.final_raw)
      && fs.existsSync(path.join(benchOut, e.final_raw)))
    && !/(baseline|precomputed|combined|pure|claude-r1)/i.test(blindManifestRaw),
    'M1a: baseplan-bench.mjs drives all 4 arms via /v1/judge with isolated --config, tracks tool rounds/commit/cache, emits blind-key.json + anonymized blind-render-manifest.json');

  // BP-C7 guards: --bridge + --start-bridge refused, --fake + --bridge refused, missing CoreTests without --fake-tool refused, defaultToolExe uses CoreTests
  const expectErr = (fn, re) => {
    try { fn(); return false; } catch (e) { return re.test(String(e.message || e)); }
  };
  const bothBridgeErr = expectErr(
    () => parseBenchArgs(['--cases', benchCases, '--bridge', 'http://127.0.0.1:8331', '--start-bridge', '0']),
    /--bridge and --start-bridge/i,
  );
  const fakeBridgeErr = expectErr(
    () => parseBenchArgs(['--cases', benchCases, '--fake', '--bridge', 'http://127.0.0.1:' + PORT]),
    /--fake cannot be used with --bridge/i,
  );
  let noSilentFallbackErr = false;
  try {
    await runBench(['--cases', benchCases, '--arms', 'baseline', '--config', benchConfig, '--fake', '--tool-exe', path.join(T, 'missing', 'CoreTests.exe'), '--out', path.join(T, 'bench-missing')]);
  } catch (e) {
    noSilentFallbackErr = /BasePlanTool executable not found/i.test(String(e.message || e));
  }
  const defExe = defaultToolExe();
  ok(bothBridgeErr && fakeBridgeErr && noSilentFallbackErr && /CoreTests(\.exe|\.dll)?$/i.test(defExe),
    `BP-C7 bench guards: reject --bridge+--start-bridge (${bothBridgeErr}), reject --fake+--bridge (${fakeBridgeErr}), forbid silent fake-tool fallback (${noSilentFallbackErr}), defaultToolExe=${path.basename(defExe)}`);
}

// 14. Use the isolated fake bridge and the fake tool, including direct designs and the turn after a check.
{
  const run = async (name, options = [], arm = 'combined') => {
    const dir = path.join(T, 'review-' + name);
    fs.mkdirSync(dir, { recursive: true });
    fs.writeFileSync(path.join(dir, 'case.json'), JSON.stringify({ kind: 'base_plan', first_design: name === 'first' }));
    const result = await runBench([
      '--cases', dir, '--arms', arm, '--members', 'claude', '--bridge', 'http://127.0.0.1:' + PORT,
      '--fake-tool', '--out', path.join(T, 'review-out'), ...options,
    ]);
    return result.runs[0];
  };
  const kept = await run('keep');
  const evidence = kept.review.simulations[0];
  const sent = fs.readFileSync(path.join(kept.run_dir, 'round-2', 'review-turn.txt'), 'utf8');
  const wrapped = JSON.parse(fs.readFileSync(path.join(kept.run_dir, evidence.request), 'utf8'));
  const original = JSON.parse(fs.readFileSync(path.join(kept.run_dir, 'round-1', 'raw.txt'), 'utf8'));
  ok(kept.comparison_pass && kept.rounds === 2 && kept.tool_calls === 1 && kept.committed
     && kept.review.reviewed && kept.review.same_draft && kept.review.same_layout && kept.review.decision === 'commit'
     && kept.review.decision_why === '검토 후 확정'
     && evidence.source === 'automatic' && evidence.presented_round === 2 && evidence.reply_round === 2
     && sent.includes('avg_walk_steps=4') && kept.review.initial.avg_walk_steps === 4 && kept.review.final.avg_walk_steps === 4
     && JSON.stringify(wrapped.calls[0].args.draft) === JSON.stringify(original),
     'A successful direct plan gets one simulation with its original coordinates, then the model can commit it');
  const revised = await run('revise');
  const explained = await run('explain');
  ok(revised.comparison_pass && !revised.committed && revised.rounds === 2 && revised.tool_calls === 1
     && revised.review.decision === 'submit' && !revised.review.same_layout && !revised.review.same_draft
     && explained.review.same_layout && !explained.review.same_draft,
     'The review distinguishes a revised layout from an explanation edit and accepts the next full plan directly');
  const lookup = await run('lookup');
  const manual = await run('manual');
  ok(lookup.rounds === 3 && lookup.tool_calls === 2 && lookup.committed && lookup.review.simulations[0].source === 'automatic'
     && manual.rounds === 2 && manual.tool_calls === 1 && manual.review.reviewed && manual.review.same_draft
     && manual.review.simulations[0].source === 'model' && manual.comparison_pass,
     'Looking up sites still allows a review, while an explicit simulation prevents an extra forced check');
  const fixed = await run('fix');
  const failed = await run('failed', ['--max-rounds', '1']);
  const stale = await run('stale', ['--max-rounds', '2']);
  ok(fixed.rounds === 2 && fixed.tool_calls === 1 && fixed.review.initial.committable === false && fixed.comparison_pass
     && failed.review.reviewed && !failed.committed && !failed.comparison_pass && !failed.submitted && failed.rounds === 2
     && stale.review.simulations.length === 2 && !stale.committed && !stale.comparison_pass && stale.rounds === 3,
     'One failed-plan review allows correction and never authorizes a rejected or superseded draft');
  const first = await run('first');
  const pure = await run('keep', [], 'pure');
  const short = await run('keep', ['--deadline-sec', '15']);
  const capped = await run('lookup', ['--max-rounds', '1']);
  ok(first.tool_calls === 0 && first.rounds === 1 && first.review.skipped_reason === 'first_design'
     && pure.tool_calls === 0 && pure.rounds === 1 && pure.review.skipped_reason === 'other_arm'
     && short.comparison_pass && short.rounds === 1 && !short.review.reviewed && short.review.skipped_reason === 'deadline_reserve'
     && capped.rounds === 2 && capped.tool_calls === 1 && capped.comparison_pass && capped.review.skipped_reason === 'round_limit',
     'First design, other arms and direct final turns keep the old call budget and report why review was skipped');
  const late = await run('late', ['--deadline-sec', '37']);
  ok(late.rounds === 2 && late.tool_calls === 0 && late.force_final && late.comparison_pass
     && late.review.reviewed && late.review.direct_feedback?.reply_round === 2 && late.review.initial.committable === false
     && late.review.final.committable === true && late.review.skipped_reason === 'deadline_reserve',
     'A late direct rejection still gets one correction within the reserve and never opens an extra tool round');
}

// 15. farm_snapshot / retry_note validation & single-shot farm_plan backward compatibility
{
  const farmBads = [
    ['farm_snapshot on base_area', body({ kind: 'base_area', farm_snapshot: { v: 1 } })],
    ['farm_snapshot array', body({ kind: 'farm_plan', farm_snapshot: [] })],
    ['farm_snapshot string', body({ kind: 'farm_plan', farm_snapshot: 'raw' })],
    ['farm_snapshot over 256KB', body({ kind: 'farm_plan', farm_snapshot: { pad: 'x'.repeat(263000) } })],
    ['retry_note non-string', body({ kind: 'farm_plan', retry_note: 123 })],
    ['retry_note over 8000', body({ kind: 'farm_plan', retry_note: 'r'.repeat(8001) })],
  ];
  let fbOk = true;
  const fbRes = [];
  for (const [name, b] of farmBads) {
    const r = await req('POST', '/v1/judge', b);
    fbRes.push(`${name}:${r.status}`);
    if (r.status !== 400 || r.j?.error !== 'bad request') fbOk = false;
  }
  const rLegacyFarm = await req('POST', '/v1/judge', body({ kind: 'farm_plan', map_text: '[밭 계획] 단발 하위호환', map_hash: 'farmlegacy00001' }));
  const sLegacyFarm = seen().pop();
  ok(fbOk && checkRequest(body({ kind: 'farm_plan', farm_snapshot: { v: 1 }, retry_note: '확인' })) === null
    && rLegacyFarm.status === 200 && rLegacyFarm.j.ok && sLegacyFarm.brief === JUDGE_SYS && sLegacyFarm.turn === '[밭 계획] 단발 하위호환',
    `farm_snapshot/retry_note invalid forms → 400 (${fbRes.join(', ')}); farm_plan without farm_snapshot keeps single-shot path`);
}

child.kill();
console.log(fails === 0 ? `ALL ${checks} CHECKS OK` : `FAILED ${fails} of ${checks}`);
process.exit(fails ? 1 : 0);
