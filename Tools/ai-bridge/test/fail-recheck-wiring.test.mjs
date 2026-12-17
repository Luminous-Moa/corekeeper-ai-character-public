// fail-recheck-wiring.test.mjs — the past failures of a chosen plan (fail-recheck.mjs) in the running bridge, with a fake member CLI
// and a fake role checker, on the 2026-11-28 records (fixtures/fail-recheck): a set answer of HeartBerrySeed at where farm is asked once
// more inside the decision and the second answer is the mod's; the role check then runs on that answer, its re-ask turn carries the
// facts block only (one "너의 앞선 답": its own); an answer at the rect where it was done is not asked; the mark file turns it off
// with no restart (the turn's bytes are the same on and off); failRecheck.members leaves a member out.
// Run: node test/fail-recheck-wiring.test.mjs   (starts bridge.mjs on port 8397 with a temp config; nothing is written to the real logs/ or AIPlayers)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import http from 'node:http';
import net from 'node:net';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual } from 'node:util';
import { DatabaseSync } from 'node:sqlite';
import { records, staleOf, createFailRecheck, collectShown } from '../fail-recheck.mjs';
import { createPlan } from '../plan.mjs';
import { createSceneRecord } from '../scene-record.mjs';
import { createSelector } from '../select.mjs';
import { assemble } from '../assemble.mjs';
import { MemIndex, FileStore } from '../memstore.mjs';
import { findGame } from '../memory.mjs';
import * as kg from '../../knowledge/kg.mjs';
import { driveF7 } from './f7-fixture.mjs';
import { createFront } from '../front.mjs';
import { contextOf } from '../memory.mjs';
import { goalFrom, worldFacts, makePlanBody } from './report-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const KG = process.env.KG_DATA || path.resolve(HERE, '..', '..', 'knowledge', 'data');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${String(extra).slice(0, 900)}` : ''}`); } else console.log(`  [OK] ${what}`); };

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'fail-recheck-wiring-'));
const W = 'e'.repeat(32), ROOT = path.join(T, 'AIPlayers'), CASE = path.join(HERE, 'fixtures', 'fail-recheck', 'w0a');
const cdir = path.join(ROOT, W, 'claude');
fs.mkdirSync(cdir, { recursive: true });
fs.copyFileSync(path.join(CASE, 'farm-plots.json'), path.join(ROOT, W, 'farm-plots.json'));
fs.copyFileSync(path.join(CASE, 'claude', 'events.jsonl'), path.join(cdir, 'events.jsonl'));
fs.writeFileSync(path.join(cdir, 'exp_state.json'), JSON.stringify({ play: 600 }));
fs.writeFileSync(path.join(cdir, 'known.json'), JSON.stringify({ seenId: [], heldId: [] }));
const writeConfig = (o = {}) => fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({ aiPlayers: ROOT, kgData: KG, memSqlRead: 'off', promptSelect: false, recall: false, ...o }));
writeConfig();
const FARM = { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm', count: 20 }, RECT = { ...FARM, where: 'rect:-18,-5,-12,1', count: 18 };
fs.writeFileSync(path.join(T, 'fake.mjs'), `
import fs from 'node:fs';
export default async function (member, brief, turn, sec) {
  const rid = +(turn.match(/보고 번호 (\\d+)/) || [])[1], fail = turn.includes('지난 실패 사실 — 앞선 답의 단계') || turn.includes('지난 동료 실패 사실(기지 안 참고'), role = turn.includes('역할 검수 결과');
  fs.appendFileSync(${JSON.stringify(path.join(T, 'calls.jsonl'))}, JSON.stringify({ member, rid, fail, role, sec, turn }) + '\\n');
  const j = (o) => ({ ok: true, text: JSON.stringify({ for: { report: rid, goal_rev: 1 }, ...o }), ms: 20, detail: '', usage: { input: 1, output: 1 } });
  const FARM = ${JSON.stringify(FARM)}, RECT = ${JSON.stringify(RECT)};
  if (rid === 32) return j({ decision: 'set', goal: { ...FARM, item: '원기 베리 씨앗' }, extra: [{ item: '없는물건', count: 1 }] });
  if (rid === 33) return j({ decision: 'set', goal: { ...FARM, item: '이끼 블록' } });
  if (rid === 34) return fail ? j({ decision: 'set', goal: { ...FARM, item: '없는물건' } })
    : j({ decision: 'set', goal: FARM, valuable: { '구리 광석': true } });
  if (rid === 920) return j({ decision: 'set', goal: { do: 'goto', where: 'tile:0,0' } });
  if (rid === 921 || rid === 922 || rid === 923) return j({ decision: 'set', goal: fail ? { do: 'store', item: 'Wood' } : { do: 'store', item: 'Wood', where: 'chest:42,10' } });
  if (rid === 924) return j({ decision: 'set', goal: { do: 'store', item: 'Wood', where: 'chest:42,10' } });
  if (rid >= 900 && rid <= 903) return j({ decision: 'set', goal: { do: 'smelt', mode: 'put', item: 'CopperBar', count: 1, where: 'station:Furnace@3,-7' } });
  if (rid === 910) return j({ decision: 'set', goal: fail ? { do: 'store', item: 'Wood' } : { do: 'store', item: 'Wood', where: 'chest:InventoryChest@42,10' } });
  if (rid === 911) return j({ decision: 'set', goal: fail ? { do: 'maintain', mode: 'repair', all: true } : { do: 'maintain', mode: 'repair', all: true, where: 'station:SalvageAndRepairStation@-7,-3' } });
  if (rid === 912) return j({ decision: 'set', goal: { do: 'take', where: 'chest:42,10' } });
  if (rid === 913 || rid === 914) return j({ decision: 'set', goal: { do: 'store', where: 'chest:42,10' } });
  if (rid === 915) return j({ decision: 'set', goal: { do: 'take', item: 'CopperOre', count: 2, where: 'chest:42,10' } });
  if (rid === 916) return j({ decision: 'set', goal: { do: 'store', where: 'chest:42,10' } });
  if (rid === 10) return role ? j({ decision: 'set', goal: RECT, say: '흙 밭에 심을게' })
    : fail ? j({ decision: 'set', goal: RECT, say: '흙 밭에 심을게', standing: [{ order_id: 1, kind: 'role', text: '기지 설계를 맡는다' }] })
    : j({ decision: 'set', goal: FARM, say: '원기베리 심을게!', standing: [{ order_id: 1, kind: 'role', text: '기지 설계를 맡는다' }] });
  if (rid === 20) return j({ decision: 'set', goal: RECT, say: '흙 밭에 심을게' });
  return j({ decision: 'set', goal: FARM, say: '원기베리 심을게!' });
}`);
fs.writeFileSync(path.join(T, 'checker.mjs'), `
export default async function () { return { ok: true, ms: 30, text: JSON.stringify({ verdict: '불가능', can: '', why: '별도 LLM 호출이 정한다' }) }; }`);

const PORT = await new Promise((res, rej) => { const s = net.createServer(); s.unref(); s.on('error', rej); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => res(p)); }); });
const LOGS = path.join(T, 'logs');
let child = null, outText = '';
async function start(env = {}) {
  outText = '';
  child = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], {
    env: { ...process.env, AI_BRIDGE_HOME: T, AI_BRIDGE_PORT: String(PORT), AI_BRIDGE_CONFIG: path.join(T, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), AI_BRIDGE_FAKE_ROLE_CHECK: path.join(T, 'checker.mjs'), MEM_FRONT: '0', AI_BRIDGE_MEMBERS: 'claude,gemini', AI_BRIDGE_LOGS: LOGS, ...env },
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  child.stdout.on('data', (d) => (outText += d)); child.stderr.on('data', (d) => (outText += d));
  await new Promise((r) => { const t = setInterval(() => { if (outText.includes('listening')) { clearInterval(t); r(); } }, 50); setTimeout(() => { clearInterval(t); r(); }, 15000); });
  return outText.includes('listening');
}
async function stop() { if (!child) return; const c = child; child = null; c.kill(); await new Promise((r) => c.once('exit', r)); }
function post(body) {
  return new Promise((resolve) => {
    const req = http.request({ host: '127.0.0.1', port: PORT, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json' } }, (res) => {
      let t = ''; res.on('data', (d) => (t += d)); res.on('end', () => { try { resolve(JSON.parse(t)); } catch { resolve({ ok: false, text: t }); } });
    });
    req.on('error', () => resolve({ ok: false }));
    req.end(JSON.stringify(body));
  });
}
const jlf = (f) => (fs.existsSync(f) ? fs.readFileSync(f, 'utf8').trim().split('\n').filter(Boolean).map((l) => JSON.parse(l)) : []);
const calls = () => jlf(path.join(T, 'calls.jsonl')), jl = (f) => jlf(path.join(LOGS, f));
const host = (text) => ({ wake: { trigger: 'host_said' }, state: { work: { host_orders: [{ id: 1, text, ago_s: 2, state: '받음', active: true }] } } });
const merge4 = (base, patch = {}) => ({
  wake: { ...base.wake, ...(patch.wake || {}) },
  timeline: patch.timeline ?? base.timeline,
  state: {
    work: { ...base.state.work, ...(patch.state?.work || {}) },
    body: { ...base.state.body, ...(patch.state?.body || {}), me: { ...base.state.body.me, ...(patch.state?.body?.me || {}) } },
    world: { ...base.state.world, ...(patch.state?.world || {}) },
  },
  recent: { ...base.recent, ...(patch.recent || {}) },
});
const rep = (rid, report = {}) => makePlanBody({
  member: 'claude', world: W, report_id: rid, goal_rev: 1,
  report: merge4({ wake: { trigger: 'action_replan' }, timeline: [], state: { work: {}, body: { me: { hp: '100/100', tile: '-6,-9' } }, world: {} }, recent: {} }, report),
});
async function ask(rid, report) { const n = calls().length, out = await post(rep(rid, report)); return { out, cs: calls().slice(n) }; }
const pl = (rid) => jl('plan.jsonl').filter((x) => x.report_id === rid).at(-1);
const count = (s, w) => s.split(w).length - 1;

console.log('1. asked once more, then the role check on the second answer');
ok(await start(), 'bridge started with the fake CLI and the fake checker', outText.slice(0, 400));
ok(/fail recheck ON \(config failRecheck\.on, default on; file fail-recheck\.off in .*\), members all/.test(outText), 'the start line: on by default, every member', outText.split('\n').find((l) => l.includes('fail recheck')) || '');
{
  const a = await ask(10, host('@Claude 앞으로 기지 설계는 네가 맡아'));
  ok(a.out.ok && a.cs.length === 3 && !a.cs[0].fail && a.cs[1].fail && !a.cs[1].role && a.cs[2].role, 'three member calls in order: the answer, the past-failure re-ask, the role re-ask', JSON.stringify(a.cs.map((c) => [c.fail, c.role])));
  const t1 = a.cs[1].turn.slice(a.cs[0].turn.length);
  ok(a.cs[1].turn.startsWith(a.cs[0].turn) && t1.includes('너의 앞선 답: {') && t1.includes('"where":"farm"') && t1.includes('바로잡아 성공으로 이어진 말') && t1.includes('완료: rect:-18,-5,-12,1에서 18칸 심음') && !t1.includes('[r:e189d933.126]'), 'the re-ask turn: the first turn, the first answer, the facts with the chain (no internal [r:...])', t1);
  const t2 = a.cs[2].turn;
  ok(count(t2, '너의 앞선 답') === 1 && t2.includes('지난 실패 사실 — 앞선 답의 단계') && !t2.includes('앞선 답은 아직 게임에 전해지지 않았고, 다시 쓴 답만 전해진다. 이 사실을 보고') && t2.includes('"where":"rect:-18,-5,-12,1"'), '(k) the role re-ask: the facts block only, its own "앞선 답" (the second answer, where rect) once', t2.slice(-900));
  ok(a.out.answer.goal?.where === 'rect:-18,-5,-12,1' && !('standing' in a.out.answer), 'the mod gets the answer after both re-asks', JSON.stringify(a.out.answer));
  const p = pl(10);
  ok(p.item_names.call_idx === 2, 'the accepted role re-ask is the third call');
  ok(p.fail_recheck?.groups === 1 && p.fail_recheck.reasked && p.fail_recheck.reask_ok && p.fail_recheck.changed === true && p.fail_recheck.kept_place === false && p.calls.length === 3 && p.calls[1].fail_reask === true && p.calls[2].role_reask === true && p.role_check?.reasked,
    'plan.jsonl: fail_recheck and role_check, the calls marked', JSON.stringify(p.fail_recheck));
  const f = jl('fail-recheck.jsonl').at(-1);
  ok(f && f.report_id === 10 && f.groups[0].chain.fixed === 113 && f.went === true, 'logs/fail-recheck.jsonl: one line with the group and its chain');
}

console.log('2. not asked: the place where it was done, every pick asked again');
{
  const a = await ask(20);
  ok(a.cs.length === 1 && !pl(20).fail_recheck && a.out.answer.goal.where === 'rect:-18,-5,-12,1', 'an answer at rect:-18,-5,-12,1: one call, no fail_recheck field');
  const b = await ask(30);
  const dumpFlag = path.join(LOGS, 'prompt-dump.on');
  fs.writeFileSync(dumpFlag, '');
  let c;
  try { c = await ask(31); } finally { fs.unlinkSync(dumpFlag); }
  const logs = jl('fail-recheck.jsonl');
  ok(!('reask_answer' in logs.find(x => x.report_id === 30)), 'default log omits the raw second answer');
  ok(logs.find(x => x.report_id === 31)?.reask_answer?.includes('원기베리 심을게!'), 'prompt-dump.on records the second answer');
  ok(b.cs.length === 2 && c.cs.length === 2 && b.cs[1].fail && c.cs[1].fail, 'where farm again: asked again in each decision (no cap)');
  const repeated = await ask(32), kept = pl(32);
  ok(repeated.cs.length === 2 && repeated.cs[1].turn.includes('없는물건') && repeated.out.shape_dropped?.includes('없는물건')
    && !repeated.out.answer.extra && repeated.out.answer.goal.item === 'HeartBerrySeed' && kept.item_names.drops === 1
    && kept.item_names.call_idx === 1 && kept.item_names.raw.goal.item === '원기 베리 씨앗' && kept.item_names.raw.extra[0].item === '없는물건'
    && kept.calls.every((call, i) => call.chars === repeated.cs[i].turn.length),
    'a repeated invalid extra stays in the raw reply and shape_dropped, the mod receives the decoded goal');
  const rejected = await ask(33);
  ok(rejected.cs.length === 1 && rejected.out.error === 'parse' && !rejected.out.answer
    && rejected.out.detail.includes('이끼 블록(토양)') && pl(33).item_names.error === rejected.out.detail && pl(33).item_names.call_idx === null,
    'an ambiguous required item rejects the answer without re-asking inside the decision');
  const fallback = await ask(34), saved = pl(34);
  ok(fallback.out.ok && saved.calls.length === 2 && saved.item_names.call_idx === 0
    && saved.item_names.raw.valuable['구리 광석'] === true && saved.answer.valuable.CopperOre === true,
    'a failed re-ask retains the initial call and both versions of valuable');
}

{
  const where = 'station:Furnace@3,-7', key = 'smelt:CopperBar', run = 'fac.1', why = '가공 시설 접근: 아는 길 없음';
  const events = [['goal_start', { key, source: 'llm:claude#900' }],
    ['act', { v: 1, act: 'smelt.put', key, item: 'CopperBar', step_item: 'CopperBar', res: 'fail', why, why_code: 'approach_no_path',
      tile: [3, -7], target: { type: 'station', name: 'Furnace', where }, state: { way_id: 42, way_at: [3, -7] } }],
    ['goal_end', { key, run, outcome: 'blocked', kind: 'smelt' }]];
  fs.appendFileSync(path.join(cdir, 'events.jsonl'), '\n' + events.map(([kind, d], i) =>
    JSON.stringify({ id: 9001 + i, t: 1795868209, play: 590, sess: 'fac', kind, run, src: 'game', ents: [], d })).join('\n') + '\n');
  const wf = worldFacts({ food: { hunger: 60 }, no_path_live: [[42, 3, -7]] });
  const facRep = { wake: { trigger: 'goal_stalled' }, timeline: [{ kind: 'step_end', ago_s: 0, step: 'smelt CopperBar 1 ' + where + ' mode=put', outcome: 'blocked', basis: why }], state: { body: { me: { tile: '-37,-7' } } } };
  await post({ ...rep(900, facRep), world_facts: wf });
  const rep901 = rep(901, facRep);
  rep901.goal_facts = { ...goalFrom(rep901.report), last: { do: 'smelt', item: 'CopperBar', mode: 'put', where, outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: true, items: [] }, shown_fail_refs: [{ id: 9002 }] };
  await post({ ...rep901, world_facts: wf });
  await post({ ...rep(902, { state: { body: { me: { tile: '-90,0' } } } }), world_facts: wf });
  await post(rep(903));
  const f900 = jl('fail-recheck.jsonl').find(x => x.report_id === 900);
  const f901 = jl('fail-recheck.jsonl').find(x => x.report_id === 901);
  ok(f900?.reasked === true && pl(900).calls.length === 2, 'facility report text alone without fail_refs re-asks (2 calls)');
  ok(f901?.not_asked === 'present' && f901.groups[0].ids[0] === 9002 && pl(901).calls.length === 1, 'facility report with structured fail_refs suppresses re-ask (1 call)');
  ok(pl(902).calls.length === 2 && pl(902).calls[1].fail_reask && !calls().find(x => x.rid === 902).turn.includes('no_path_live') &&
    pl(903).calls.length === 1 && !pl(903).fail_recheck, 'v3 evidence from this report only, even outside window');

  // Stage-2 chest & maintenance wiring through plan.mjs
  const cWhere = 'chest:42,10', mWhere = 'station:SalvageAndRepairStation@-7,-3';
  const stage2Evs = [
    ['goal_start', 'ch.1', { key: 'take:CopperOre', source: 'llm:claude#909' }],
    ['act', 'ch.1', { v: 1, act: 'take', key: 'take:CopperOre', item: 'CopperOre', step_item: 'CopperOre', res: 'fail',
      why: '지목 상자 접근: 아는 길 없음', why_code: 'approach_no_path', tile: [42, 10],
      target: { type: 'chest', name: 'chest', where: cWhere }, state: { way_id: 51, way_at: [42, 10] } }],
    ['goal_end', 'ch.1', { key: 'take:CopperOre', run: 'ch.1', outcome: 'blocked', kind: 'take' }],
    ['goal_start', 'mt.1', { key: 'maintain', source: 'llm:claude#909' }],
    ['act', 'mt.1', { v: 1, act: 'maintain.repair', key: 'maintain', item: '', step_item: '', res: 'fail',
      why: '정비 시설 접근: 아는 길 없음', why_code: 'approach_no_path', tile: [-7, -3],
      target: { type: 'station', name: 'SalvageAndRepairStation', where: mWhere }, state: { way_id: 63, way_at: [-7, -3] } }],
    ['goal_end', 'mt.1', { key: 'maintain', run: 'mt.1', outcome: 'blocked', kind: 'maintain' }],
  ];
  fs.appendFileSync(path.join(cdir, 'events.jsonl'), stage2Evs.map(([kind, run, d], i) =>
    JSON.stringify({ id: 9101 + i, t: 1795868250 + i, play: 595 + i, sess: 'fac', kind, run, src: 'game', ents: [], d })).join('\n') + '\n');
  const wf2 = worldFacts({ food: { hunger: 60 }, no_path_live: [[51, 42, 10], [63, -7, -3]] });

  const out910 = await post({ ...rep(910), world_facts: wf2 });
  const fr910 = jl('fail-recheck.jsonl').find(x => x.report_id === 910);
  ok(out910.ok && pl(910).calls.length === 2 && pl(910).calls[1].fail_reask
    && fr910?.asked_groups?.[0] === 'chest|chest:42,10' && fr910.facts_text.includes('같은 자리에서') && fr910.kept_place === false,
    'wiring: pure chest store triggers 1 re-ask with place header and switches to auto-select');

  const out911 = await post({ ...rep(911), world_facts: wf2 });
  const fr911 = jl('fail-recheck.jsonl').find(x => x.report_id === 911);
  ok(out911.ok && pl(911).calls.length === 2 && pl(911).calls[1].fail_reask
    && fr911?.asked_groups?.[0] === 'maintain|station:SalvageAndRepairStation@-7,-3' && fr911.facts_text.includes('정비 수리('),
    'wiring: pure maintain repair all:true triggers 1 re-ask');

  await post({ ...rep(912), world_facts: wf2 });
  ok(pl(912).calls.length === 1 && !pl(912).fail_recheck, 'wiring: protocol-invalid take without item makes 0 re-ask calls');

  const stockNoWayBase = {
    v: 2,
    scopes: { know: { label: '아는 상자 합(남의 몫 포함)', summed: 1, items: {}, noway: [{ at: [42, 10], items: { CopperOre: 5 } }], unseen: [] } },
    outside_lines: [],
    stations: [],
    chests: [{ key: 'chest:InventoryChest@42,10', id: 'InventoryChest', x: 42, y: 10, base: 'main' }],
    noway_shown: { base: [[42, 10]], chests: [] },
  };
  await post({ ...rep(913, { state: { world: { team: { base: ['[본 기지] 가는 길 없는 상자 [장비] chest:InventoryChest@42,10 빈 칸 4/18: CopperOre 5 — 1분 전 (0,0)에서 길 못 찾음'] } } } }), stock: stockNoWayBase, world_facts: wf2 });
  const fr913 = jl('fail-recheck.jsonl').find(x => x.report_id === 913);
  ok(pl(913).calls.length === 1 && fr913?.not_asked === 'present', 'wiring: team.base + structured stock.noway_shown suppresses chest re-ask as present');

  // Real select.mjs FACTS_HEAD output (stock.knowText "; 가는 길 없는 상자 (42,10)에 5") + no_time carry cross-operation present
  const { game } = findGame(KG);
  if (game) {
    const briefRaw = fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8');
    const selector = createSelector({ game, briefRaw, cfg: { promptSelect: true, selectBrief: false, selectCut: false, selectFacts: true } });
    const stockBody = {
      v: 2,
      scopes: { know: { label: '아는 상자 합(남의 몫 포함)', summed: 1, items: {}, noway: [{ at: [42, 10], items: { CopperBar: 5 } }], unseen: [] } },
      outside_lines: [],
      stations: [{ key: 'station:CopperWorkbench@4,0', kind: 'station', id: 'CopperWorkbench', x: 4, y: 0, in_view: false }],
      chests: [{ key: 'chest:InventoryChest@42,10', id: 'InventoryChest', x: 42, y: 10, base: '' }],
    };
    const selReport = {
      wake: { trigger: 'host_said' },
      timeline: [{ kind: 'chat', id: 1, ago_s: 1, who: 'Host', host: true, to_me: true, text: '@Claude 구리 모루 1개 만들어 줘' }],
      state: {
        work: { host_orders: [{ id: 1, text: '@Claude 구리 모루 1개 만들어 줘', ago_s: 1, state: '받음', active: true }] },
        body: { me: { hp: '100/100', tile: '0,0', bag: {} } },
        world: { places: [], chests: [], smelt_stations: [], can_do: {}, team: { base: [] } },
      },
      recent: {},
    };
    const knownView = kg.openView(game, { seenId: ['CopperWorkbench', 'Furnace', 'CopperOre', 'CopperBar', 'CopperAnvil', 'Wood'].map(n => +game.byName.get(n).slice(2)), heldId: [] });
    const built = assemble({ selector, body: { report_id: 914, goal_rev: 1, report: selReport }, brief: briefRaw }, {
      pk: 'w/claude', report: selReport, view: knownView, name: 'Claude', hostName: 'Host', stock: stockBody, goalFacts: goalFrom(selReport),
    });
    const selectorOff = createSelector({ game, briefRaw, cfg: { promptSelect: true, selectBrief: false, selectCut: false, selectFacts: false } });
    const builtNoFacts = assemble({ selector: selectorOff, body: { report_id: 914, goal_rev: 1, report: selReport }, brief: briefRaw }, {
      pk: 'w/claude', report: selReport, view: knownView, name: 'Claude', hostName: 'Host', stock: stockBody, goalFacts: goalFrom(selReport),
    });
    const frLocal = createFailRecheck({ logsDir: null, now: () => 1795868400000 });
    const idxLocal = new MemIndex(cdir, game); idxLocal.refresh();
    const stLocal = new FileStore(idxLocal, { member: 'claude' });
    const noPathSet = new Set(['51,42,10']);
    let askedFacts = 0, askedNoFacts = 0, askedCarry = 0;
    const hFacts = await frLocal.run({
      loop: { answer: { decision: 'set', goal: { do: 'store', where: cWhere } }, calls: [], rounds: [] },
      baseTurn: built.turn, recvAt: 1795868400000, deadlineMs: 60000, p90Sec: 10,
      shown: collectShown({ world: W, member: 'claude', reportRefs: built.failRefs, reportNoWayChests: built.noWayChests }),
      member: 'claude', world: W, key: `${W}/claude`, ctx: { store: stLocal, recvAt: 1795868400000 },
      noPathLive: noPathSet, chat: async () => { askedFacts++; return { ok: true, ms: 5, text: '{}' }; },
    });
    const hNoFacts = await frLocal.run({
      loop: { answer: { decision: 'set', goal: { do: 'store', where: cWhere } }, calls: [], rounds: [] },
      baseTurn: builtNoFacts.turn, recvAt: 1795868400000, deadlineMs: 60000, p90Sec: 10,
      shown: collectShown({ world: W, member: 'claude', reportRefs: builtNoFacts.failRefs, reportNoWayChests: builtNoFacts.noWayChests }),
      member: 'claude', world: W, key: `${W}/claude`, ctx: { store: stLocal, recvAt: 1795868400000 },
      noPathLive: noPathSet, chat: async () => { askedNoFacts++; return { ok: true, ms: 5, text: '{}' }; },
    });
    ok(built.facts.includes('가는 길 없는 상자 (42,10)에 5') && built.noWayChests.includes('chest:42,10')
      && askedFacts === 0 && hFacts?.log.not_asked === 'present'
      && builtNoFacts.noWayChests.length === 0 && askedNoFacts === 1,
      'wiring: real select.mjs FACTS_HEAD structured noWayChests suppresses chest re-ask (and re-asks when selectFacts is off)', built.facts.slice(0, 400));

    // no_time carry on take -> next turn store at same chest suppressed via structured carriedRefs
    const hCarry = await frLocal.run({
      loop: { answer: { decision: 'set', goal: { do: 'take', item: 'CopperOre', count: 2, where: cWhere } }, calls: [], rounds: [] },
      baseTurn: 'report-1', recvAt: 1795868400000, deadlineMs: 1, p90Sec: 10,
      member: 'claude', world: W, key: `${W}/claude`, ctx: { store: stLocal, recvAt: 1795868400000 },
      noPathLive: noPathSet, chat: async () => { askedCarry++; return { ok: true, ms: 5, text: '{}' }; },
    });
    const carriedBlock = frLocal.takeCarried(`${W}/claude`);
    const nextBuilt = assemble({ body: { report_id: 916, goal_rev: 1, report: { wake: { trigger: 'periodic' }, timeline: [] } }, brief: briefRaw, blocks: { failCarried: carriedBlock.text } });
    const hNext = await frLocal.run({
      loop: { answer: { decision: 'set', goal: { do: 'store', where: cWhere } }, calls: [], rounds: [] },
      baseTurn: nextBuilt.turn, recvAt: 1795868400000, deadlineMs: 60000, p90Sec: 10,
      shown: collectShown({ world: W, member: 'claude', reportRefs: nextBuilt.failRefs, reportNoWayChests: nextBuilt.noWayChests, carriedRefs: carriedBlock.refs }),
      member: 'claude', world: W, key: `${W}/claude`, ctx: { store: stLocal, recvAt: 1795868400000 },
      noPathLive: noPathSet, chat: async () => { askedCarry++; return { ok: true, ms: 5, text: '{}' }; },
    });
    ok(hCarry?.log.not_asked === 'no_time' && !!carriedBlock.text && carriedBlock.refs.length > 0 && askedCarry === 0 && hNext?.log.not_asked === 'present',
      'wiring: no_time carry of take suppresses next-turn store at same chest via assemble + structured carriedRefs');
  }
}

console.log('3. the mark file: off with no restart, the same turn bytes on and off');
{
  fs.writeFileSync(path.join(LOGS, 'fail-recheck.off'), '');
  const off = await ask(40);
  ok(off.cs.length === 1 && !pl(40).fail_recheck && off.out.answer.goal.where === 'farm', 'off: no re-ask, no field; the first answer goes');
  fs.rmSync(path.join(LOGS, 'fail-recheck.off'));
  const on = await ask(40);
  ok(on.cs.length === 2 && on.cs[0].turn === off.cs[0].turn, 'on again: asked; the first turn is the same bytes on and off');
}
console.log('4. blocked farm report attaches host chain on turn 0 with 0 extra calls');
{
  const blockedRep = {
    wake: { trigger: 'goal_stalled' },
    timeline: [{ kind: 'step_end', ago_s: 0, goal: '밭 가꾸기(일구기·심기·물 주기·거두기) · mode=plant · item=HeartBerrySeed · where=rect:-6,-10,-5,-10', outcome: 'blocked', basis: '안 된 칸 (-6,-10) (-5,-10) (-7,-10) 외 3칸 · 근거: 범위 다 봄 — mode plant' }],
  };
  const body45 = rep(45, blockedRep);
  body45.goal_facts = { ...goalFrom(body45.report), last: { do: 'farm', item: 'HeartBerrySeed', mode: 'plant', where: 'rect:-6,-10,-5,-10', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: false, items: [] } };
  const n45 = calls().length, out45 = await post(body45);
  const a = { out: out45, cs: calls().slice(n45) };
  const t0 = a.cs[0]?.turn || '';
  ok(a.out.ok && t0.includes('끝난 농사 막힘 결과와 이어진 호스트 말 사슬') && t0.includes('바로잡아 성공으로 이어진 말') && !t0.includes('[r:e189d933.126]'),
    'blocked farm report (standalone Korean AIGoalText): host chain attached on turn 0 without internal run keys', t0.slice(-700));
}
await stop();

writeConfig({ promptDump: 'false' });
ok(await start(), 'bridge started with promptDump set to the string "false"');
{
  await ask(49);
  const line = jl('fail-recheck.jsonl').find(x => x.report_id === 49);
  ok(line?.reask_ok === true && !('reask_answer' in line), 'string "false" leaves the raw second answer out of the log');
}
await stop();

console.log('5. failRecheck.members leaves a member out');
writeConfig({ failRecheck: { on: true, members: ['gemini'] } });
ok(await start() && /fail recheck ON .*members gemini/.test(outText), 'the start line names the members');
{
  const a = await ask(50);
  ok(a.cs.length === 1 && !pl(50).fail_recheck, 'claude is not asked');
}
await stop();

console.log('6. F7: successful farm locations and the 7b failures seen by the final decision');
{
  const cases = await driveF7(T, KG);
  ok(cases.length === 19, 'F7 uses the real game graph (KG_DATA) for the tile and area decisions');
  // One older area failure and enough later attempts to cross the minimum configurable front limit.
  const areaCase = cases.find(c => c.rid === 68);
  async function atLimit(max, measured = true) {
    const store = areaCase.store(), end = areaCase.source.input.find(e => e.id === 543);
    for (let id = 547; id <= 555; id++) {
      const run = end.sess + '.' + id;
      store.index.add({ ...end, id, run, t: 1796894110 + id - 547, play: 3110 + id - 547,
        d: { ...end.d, run, acts: measured && id === 555 ? end.d.acts : undefined } });
    }
    const world = end.world, member = end.char, report = host('@Claude 네가 거둔 자리가 어디야?');
    const ctx = contextOf(store, { world, member, game: store.index.game, tile: [6, -11] });
    ctx.recvAt = 1796894400000; ctx.memTime = true;
    const front = createFront({ readKey: false, env: { MEM_FRONT: '1', MEM_FRONT_NEW: '1', MEM_FRONT_GATE_N: '1', MEM_FRONT_SAFE_MAX: String(max) },
      gate: async () => ({ ok: true, pPast: 1, pGame: 0, ms: 1 }), call: async () => ({ ok: true, ms: 1,
        text: JSON.stringify({ recall: [{ q: 'when', kind: 'act|goal_end', t: [1796894101, 1796894400] }] }) }) });
    return await front.run({ member, world, name: 'Claude', reportId: 78, report, ctx, goalFacts: goalFrom(report) });
  }
  const plain = await atLimit(40000, false), max = plain.block.length, expanded = await atLimit(40000);
  ok(max > 1000 && plain.block.includes('[e:545]') && plain.failRefs.some(r => r.id === 545) && !plain.block.includes('x=14 y=-7') && expanded.block.includes('x=14 y=-7') && expanded.block.length > max,
    'F7: a fresh success expands the when result beyond the original exact limit');
  const atExact = await atLimit(max), atPlus1 = await atLimit(max + 1);
  ok(atExact.block === plain.block && atExact.failRefs.some(r => r.id === 545) && atPlus1.block === plain.block && atPlus1.failRefs.some(r => r.id === 545),
    'F7: the original failure, all rows, and failRefs survive at the limit and one above (N13)');
  const below = await atLimit(max - 1);
  ok(!below.block.includes('[e:545]') && !below.failRefs.some(r => r.id === 545) && below.block.includes('줄임:') && below.block.length < max,
    'F7: one below the limit, the absent failure and its ref stay absent');
  for (const scene of cases) {
    const { rid, direct, cut, original, cleared, area, source, queries, out, log, first, turn, turns, auto, goal, f, run, target, x, y } = scene;
    ok(out.ok && isDeepStrictEqual(out.answer.goal, goal) && log.select.on === source.selector && log.rounds === Number(!!direct)
      && auto?.report_id === rid && auto.mode === 'speech' && isDeepStrictEqual(auto.queries, queries)
      && auto.results?.every((r) => !r.err) && first.includes('이 낱말에 맞는 공개 규칙 없음'),
      `F7 #${rid}: selected report, speech queries and compact rule miss`, JSON.stringify(auto));
    if (original) {
      ok(!f && !log.fail_recheck && turns.length === 1 && turn.includes('[e:540]') && turn.includes('[e:541]'), '7b alone: both failures visible, neither persistent', turn);
      continue;
    }
    if (area) {
      const visible = [68, 78].includes(rid);
      const key = 'farm.' + goal.mode + '|' + (goal.item || '') + '|' + goal.where;
      const phrase = area.synthetic ? '수확 2칸' : '심기 뿌리 씨앗 2칸';
      const progress = turn.split('\n').find(l => l.includes(`[r:${run}]`) && l.includes(phrase));
      ok(turn.includes(area.evidence.replace('RootSeed', '뿌리 씨앗')) && !!progress === (rid !== 66) && (scene.entry || !progress?.includes('x='))
        && !/[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}|■/.test(turn),
        `F7 #${rid}: report evidence and only the requested progress reach the member`, turn.slice(-1500));
      if (rid === 68 || rid === 69) ok(cut ? auto.count_cut === 1 && !turn.includes('[e:545]') : turn.includes('[e:545]') && turn.includes('farm.plant 뿌리 씨앗 막힘'),
        `F7 #${rid}: the actual area failure ${cut ? 'was cut' : 'is present'}`);
      if (direct) ok(!first.includes(phrase) && turn.slice(first.length).includes(phrase), 'the item came from direct recall');
      if (scene.prefetch) ok(log.prefetch_used && first.includes('prefetched (') && first.includes(phrase), 'the item came from the previous decision’s prefetch');
      if (scene.entry) ok(auto.entry_cut > 0 && progress?.includes('…(이 항목'), 'the success summary is itself partially cut', progress);
      if (scene.safe) ok(auto.safe_cut && first.includes('…(줄임:'), 'the overall front cap was applied');
      if (rid === 71 || rid === 75) ok(count(turn, phrase) === 1 && count(turn, '심기 RootSeed 2칸') === 1 && (rid === 71 ? turn.includes(source.body.report.state.work.host_orders[0].text) : turn.includes('[e:547]')),
        'a host quote identical to the generated progress stays in turn without falsely suppressing 545');
      if (rid === 76) ok(turn.includes('[e:546]') && turn.includes('farm:뿌리 씨앗'), 'goal_end key alone stays in turn without falsely suppressing 545');
      if (rid === 78) ok(turn.includes(source.body.report.state.work.host_orders[0].text)
        && turn.includes('목표 막힘: 농사 심기 뿌리 씨앗 · where=rect:9,-6,10,-4 — 범위 안 심을 빈 칸 0(한 칸 제외, Crystal)')
        && source.body.goal_facts?.shown_fail_refs?.[0]?.id === 545
        && f?.not_asked === 'present', 'positive pair: detailed C# failure event and matching goal_facts.shown_fail_refs for 545 suppress re-ask');
      ok(f?.groups.length === 1 && f.groups[0].key === key && isDeepStrictEqual(f.groups[0].ids, [545])
        && f.present === Number(visible) && isDeepStrictEqual(f.asked_groups, visible ? undefined : [key]) && f.reasked === !visible
        && log.fail_recheck?.present === f.present && turns.length === 1 + Number(!!direct) + Number(!visible)
        && (visible ? f.not_asked === 'present' : f.reask_ok && turns.at(-1).includes(f.facts_text) && (!progress || turns.at(-1).includes(progress))),
        `F7 #${rid}: area group 545, present=${Number(visible)}, reasked=${!visible}, original turn retained`, JSON.stringify(f));
      continue;
    }
    const groupKey = 'farm.harvest||';
    const prior = first.split('\n').find((l) => l.includes('[r:ba417e10.488]'));
    ok(prior?.includes('x=15 y=-7') && !prior.includes('15,-7'), `F7 #${rid}: earlier success shown as separate axes in the first turn`, prior);
    if (direct) {
      const search = turn.slice(first.length);
      const success = (text) => text.split('\n').some((l) => l.includes(`[r:${run}]`) && l.includes('x=14 y=-7') && l.includes('x=16 y=-6')
        && !l.includes('Dirt') && !l.includes('옆에 설 칸 없음'));
      ok(first.includes('목표 끝 24') && first.includes('[e:543]') && !first.includes('[e:537]') && search.includes(`[e:${direct}]`),
        `F7 #${rid}: folded unrelated goals, kept the harvest and followed e:${direct}`, search);
      ok(success(first) && success(search), `F7 #${rid}: near and direct recall show the two 7b success tiles without failure details`, search);
    }
    if (cleared) {
      const rec = records(scene.store()), r = rec.rows.find((e) => e.id === 540);
      ok(staleOf(rec, r, rec.pos.get(r)).stale && !f && !log.fail_recheck && turns.length === 2, 'later harvest on the same tile resolves 540, released NoStand causes no new group');
      continue;
    }
    const visible = !cut && direct !== 541, ask = !visible;
    const full = (id, tile) => turn.split('\n').some((l) => l.includes(`[e:${id}]`) && l.includes(tile) && l.includes('Dirt') && l.includes(target.why));
    ok(full(540, '(15,-7)') === visible && full(541, '(17,-6)') === (!cut && direct !== 540)
      && (!cut || (auto.count_cut > 0 && turn.includes('[e:538]') && !turn.includes('Dirt') && !turn.includes('옆에 설 칸 없음'))),
      `F7 #${rid}: failure evidence before recheck${cut ? ' (front count cut)' : ''}`, turn.slice(-1500));
    const p = log.fail_recheck;
    ok(f?.groups.length === 1 && f.groups[0].key === groupKey && isDeepStrictEqual(f.groups[0].ids, [540])
      && isDeepStrictEqual(f.groups[0].runs, [run]) && f.groups[0].tiles === 1 && f.present === Number(visible)
      && isDeepStrictEqual(f.asked_groups, ask ? [groupKey] : undefined) && f.reasked === ask && f.went
      && p?.groups === 1 && p.present === f.present && p.reasked === ask && turns.length === 1 + Number(!!direct) + Number(ask)
      && (ask ? f.reask_ok && turns.at(-1).includes(f.facts_text) && f.facts_text.includes('(15,-7)') : f.not_asked === 'present'),
      `F7 #${rid}: groups=[540], present=${Number(visible)}, asked_groups=${ask ? groupKey : 'none'}, reasked=${ask}`, JSON.stringify(f));
    if (direct === 541) {
      ok(f?.present === 0 && f?.reasked === true && turn.includes('[e:541]') && prior?.includes('x=15 y=-7'),
        '541 alone plus earlier success coordinates never suppresses 540');
    }
  }
}

console.log('7. in-base peer failure recheck wiring, peerIndexes isolation, memSqlRead modes, scene-record, and fallback');
{
  const gdir = path.join(ROOT, W, 'gemini');
  fs.mkdirSync(gdir, { recursive: true });
  fs.writeFileSync(path.join(gdir, 'events.jsonl'), '');
  fs.writeFileSync(path.join(gdir, 'exp_state.json'), JSON.stringify({ play: 600 }));
  fs.writeFileSync(path.join(gdir, 'known.json'), JSON.stringify({ seenId: [], heldId: [] }));

  writeConfig({ failRecheck: { on: true }, sceneRecord: { on: true } });
  ok(await start(), 'bridge restarted for peer wiring tests', outText.slice(0, 400));

  const peerWf = worldFacts({
    food: { hunger: 60 },
    no_path_live: [],
    peer_base_live: { active_base: 0, peers: { claude: { no_path: [[51, 42, 10]] } } },
  });
  const gemRep = (rid, extra = {}) => makePlanBody({
    member: 'gemini', world: W, report_id: rid, goal_rev: 1,
    report: { wake: { trigger: 'action_replan' }, timeline: [], state: { work: {}, body: { me: { hp: '100/100', tile: '0,0' } }, world: {} }, recent: {} },
    ...extra,
  });

  // (a) Ordinary turn (goto): 0 extra lines, 1 call
  const n920 = calls().length;
  const out920 = await post({ ...gemRep(920), world_facts: peerWf });
  const cs920 = calls().slice(n920);
  ok(out920.ok && cs920.length === 1 && !cs920[0].turn.includes('지난 동료 실패 사실') && !pl(920).fail_recheck,
    'peer wiring: ordinary goto turn adds 0 lines and makes 1 call');

  // (b) Gemini picks Claude's blocked chest -> 1 peer re-ask, fail-recheck.jsonl + plan.jsonl + scene-record verbatim
  const n921 = calls().length;
  const out921 = await post({ ...gemRep(921), world_facts: peerWf });
  const cs921 = calls().slice(n921);
  const fr921 = jl('fail-recheck.jsonl').find((x) => x.report_id === 921);
  const pl921 = pl(921);
  ok(out921.ok && cs921.length === 2 && cs921[1].fail
    && fr921?.groups?.[0]?.source === 'peer' && fr921.groups[0].peer_member === 'claude'
    && fr921.facts_text.includes('지난 동료 실패 사실(기지 안 참고') && fr921.facts_text.includes('[Claude, ')
    && pl921.fail_recheck?.peer_groups === 1 && pl921.calls[1].fail_reask === true,
    'peer wiring: Gemini picking Claude blocked chest re-asks once and logs source=peer, peer_member=claude, peer_groups=1',
    JSON.stringify({ fr921: fr921?.groups, pl921: pl921?.fail_recheck }));

  // (e) scene-record preserves raw body.world_facts.peer_base_live verbatim
  await new Promise((r) => setTimeout(r, 150));
  const sceneDir = path.join(LOGS, 'scenes');
  const sceneFiles = fs.existsSync(sceneDir) ? fs.readdirSync(sceneDir).filter((f) => f.includes('gemini-r921')) : [];
  const sceneJson = sceneFiles.length ? JSON.parse(fs.readFileSync(path.join(sceneDir, sceneFiles[0]), 'utf8')) : null;
  ok(sceneJson && isDeepStrictEqual(sceneJson.body?.world_facts?.peer_base_live, peerWf.peer_base_live),
    'peer wiring: scene-record preserves raw body.world_facts.peer_base_live verbatim');

  // (f) logs/fail-recheck.off toggle suppresses peer re-ask immediately with byte-identical turn 0
  fs.writeFileSync(path.join(LOGS, 'fail-recheck.off'), '');
  const n922 = calls().length;
  const out922 = await post({ ...gemRep(922), world_facts: peerWf });
  const cs922 = calls().slice(n922);
  const pl922Off = pl(922);
  fs.rmSync(path.join(LOGS, 'fail-recheck.off'));
  const n923 = calls().length;
  const out923 = await post({ ...gemRep(922), world_facts: peerWf });
  const cs923 = calls().slice(n923);
  ok(out922.ok && cs922.length === 1 && !pl922Off.fail_recheck
    && out923.ok && cs923.length === 2 && cs923[0].turn === cs922[0].turn,
    'peer wiring: fail-recheck.off turns peer re-ask off with byte-identical first turn');

  // (g) Malformed peer_base_live: 0 errors/warnings and own recheck stays intact
  const badPeerWf = worldFacts({ food: { hunger: 60 }, no_path_live: [[51, 42, 10]], peer_base_live: { active_base: -1, peers: 'bad' } });
  const n924 = calls().length;
  const out924 = await post({ ...rep(924), world_facts: badPeerWf });
  const cs924 = calls().slice(n924);
  ok(out924.ok && cs924.length === 2 && !pl(924).select?.world_facts_warning && pl(924).fail_recheck?.reasked === true && !('peer_groups' in (pl(924).fail_recheck || {})),
    'peer wiring: malformed peer_base_live emits 0 warnings and keeps own recheck working');

  await stop();

  // (c) Concurrent decision + log rotation isolation (peerIndexes separate from own indexes)
  // (d) memSqlRead 3 modes (off / shadow / on) with a real schema-6 SQLite DB fixture:
  //     asserts on mem_src="db", shadow comparison (mismatch 0), and unpolluted rows / recall / memdb_note across rotation
  const buildRealMemoryDb = (dbPath, worldId, memberEvents) => {
    const db = new DatabaseSync(dbPath);
    try {
      db.exec(`
        CREATE TABLE database_meta(id INTEGER PRIMARY KEY CHECK(id=1), world_id TEXT NOT NULL, generation_id TEXT NOT NULL, schema_version INTEGER NOT NULL, active_catalog TEXT, committed_sequence INTEGER NOT NULL DEFAULT 0, created_utc INTEGER NOT NULL, ready INTEGER NOT NULL DEFAULT 0);
        CREATE TABLE write_batches(batch_uuid TEXT PRIMARY KEY, producer_epoch TEXT NOT NULL, source_seq INTEGER NOT NULL, input_hash TEXT NOT NULL, committed_sequence INTEGER NOT NULL UNIQUE, member_id TEXT, kind TEXT NOT NULL, records INTEGER NOT NULL, status TEXT NOT NULL DEFAULT 'applied', reason TEXT, committed_utc INTEGER NOT NULL);
        CREATE TABLE members(member_id TEXT PRIMARY KEY, first_sequence INTEGER NOT NULL);
        CREATE TABLE entities(entity_id INTEGER PRIMARY KEY, kind TEXT NOT NULL, scope TEXT NOT NULL, catalog_id TEXT NOT NULL DEFAULT '', source_id TEXT NOT NULL, name TEXT, static_json TEXT, created_sequence INTEGER NOT NULL);
        CREATE TABLE play_sessions(member_id TEXT NOT NULL, session_id TEXT NOT NULL, started_utc INTEGER, started_play REAL, first_sequence INTEGER NOT NULL, PRIMARY KEY(member_id, session_id));
        CREATE TABLE events(event_id INTEGER PRIMARY KEY, scope TEXT NOT NULL, member_id TEXT, session_id TEXT, source TEXT NOT NULL, source_event_id INTEGER, kind TEXT NOT NULL, actor TEXT, run_id TEXT, src TEXT, occurred_utc INTEGER, known_utc INTEGER, play REAL, committed_sequence INTEGER NOT NULL, payload_schema TEXT NOT NULL, payload_json TEXT NOT NULL);
        CREATE TABLE event_entities(event_id INTEGER NOT NULL, ord INTEGER NOT NULL, entity_id INTEGER NOT NULL, role TEXT NOT NULL, PRIMARY KEY(event_id, ord));
        CREATE TABLE event_places(event_id INTEGER PRIMARY KEY, member_id TEXT, coord_sys TEXT NOT NULL DEFAULT 'world', x INTEGER, y INTEGER, tile_how TEXT, cx INTEGER, cy INTEGER, cell_how TEXT, committed_sequence INTEGER NOT NULL);
        CREATE TABLE goal_runs(member_id TEXT NOT NULL, run_id TEXT NOT NULL, goal_key TEXT, goal_kind TEXT, target_entity INTEGER, to_name TEXT, source TEXT, source_raw TEXT, count INTEGER, continues INTEGER NOT NULL DEFAULT 0, start_event INTEGER, end_event INTEGER, outcome TEXT, cls TEXT, cause TEXT, got INTEGER, took INTEGER, moved INTEGER, summary_json TEXT, start_sequence INTEGER, end_sequence INTEGER, nearby_known INTEGER NOT NULL DEFAULT 0, PRIMARY KEY(member_id, run_id));
        CREATE TABLE observations(observation_id INTEGER PRIMARY KEY, member_id TEXT NOT NULL, entity_id INTEGER, aspect TEXT NOT NULL, evidence_event INTEGER NOT NULL, observed_utc INTEGER NOT NULL, complete INTEGER NOT NULL, via TEXT, coord_sys TEXT NOT NULL DEFAULT 'world', x INTEGER, y INTEGER, span_w INTEGER NOT NULL DEFAULT 1, span_h INTEGER NOT NULL DEFAULT 1, occupancy_key TEXT, identity TEXT NOT NULL, alt_of INTEGER, slots INTEGER, free INTEGER, committed_sequence INTEGER NOT NULL);
        CREATE TABLE observation_items(observation_id INTEGER NOT NULL, slot INTEGER NOT NULL, kind_entity INTEGER NOT NULL, amount INTEGER NOT NULL, state_json TEXT, PRIMARY KEY(observation_id, slot));
        CREATE TABLE entity_links(link_id INTEGER PRIMARY KEY, member_id TEXT NOT NULL DEFAULT '', from_entity INTEGER NOT NULL, relation TEXT NOT NULL, to_entity INTEGER NOT NULL, evidence_observation INTEGER, committed_sequence INTEGER NOT NULL);
        CREATE TABLE spatial_cells(member_id TEXT NOT NULL, coord_sys TEXT NOT NULL, cell_size INTEGER NOT NULL, cx INTEGER NOT NULL, cy INTEGER NOT NULL, state TEXT NOT NULL, first_event INTEGER NOT NULL, last_event INTEGER NOT NULL, first_sequence INTEGER NOT NULL, last_sequence INTEGER NOT NULL, first_utc INTEGER, last_utc INTEGER, PRIMARY KEY(member_id, coord_sys, cell_size, cx, cy, state));
        CREATE TABLE knowledge_grants(grant_id INTEGER PRIMARY KEY, member_id TEXT NOT NULL, catalog_id TEXT NOT NULL DEFAULT '', target_entity INTEGER NOT NULL, grant_type TEXT NOT NULL, evidence_event INTEGER NOT NULL, known_utc INTEGER, known_sequence INTEGER NOT NULL);
        CREATE TABLE tile_marks(member_id TEXT NOT NULL, coord_sys TEXT NOT NULL DEFAULT 'world', mark TEXT NOT NULL, x INTEGER NOT NULL, y INTEGER NOT NULL, what_entity INTEGER, tileset INTEGER, state TEXT NOT NULL, first_event INTEGER NOT NULL, first_sequence INTEGER NOT NULL, first_utc INTEGER, change_event INTEGER NOT NULL, change_sequence INTEGER NOT NULL, change_utc INTEGER, last_seen_utc INTEGER, last_seen_sequence INTEGER, PRIMARY KEY(member_id, coord_sys, mark, x, y));
        CREATE TABLE utterances(utterance_id TEXT PRIMARY KEY, space TEXT NOT NULL, from_name TEXT, to_name TEXT, role TEXT NOT NULL, text TEXT NOT NULL, cut INTEGER NOT NULL DEFAULT 0, at_utc INTEGER, src_session TEXT, src_seq INTEGER, committed_sequence INTEGER NOT NULL, x INTEGER, y INTEGER, notice_kind TEXT, line_json TEXT, file_line INTEGER);
        CREATE TABLE utterance_audience(utterance_id TEXT NOT NULL, member_id TEXT NOT NULL, relation TEXT NOT NULL, play REAL, committed_sequence INTEGER NOT NULL, PRIMARY KEY(utterance_id, member_id));
      `);
      let seq = 0, eid = 0;
      const insBatch = db.prepare('INSERT INTO write_batches(batch_uuid, producer_epoch, source_seq, input_hash, committed_sequence, member_id, kind, records, status, reason, committed_utc) VALUES(?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)');
      const insMember = db.prepare('INSERT INTO members(member_id, first_sequence) VALUES(?, ?)');
      const insSess = db.prepare('INSERT INTO play_sessions(member_id, session_id, started_utc, started_play, first_sequence) VALUES(?, ?, ?, ?, ?)');
      const insEv = db.prepare('INSERT INTO events(event_id, scope, member_id, session_id, source, source_event_id, kind, run_id, src, occurred_utc, known_utc, play, committed_sequence, payload_schema, payload_json) VALUES(?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)');
      const insPlace = db.prepare('INSERT INTO event_places(event_id, member_id, coord_sys, x, y, tile_how, cx, cy, cell_how, committed_sequence) VALUES(?, ?, ?, ?, ?, ?, ?, ?, ?, ?)');
      for (const [memberId, evs] of Object.entries(memberEvents)) {
        const firstSeq = seq + 1;
        insMember.run(memberId, firstSeq);
        insSess.run(memberId, 's1', evs[0]?.t ?? 995, evs[0]?.play ?? 0, firstSeq);
        for (const e of evs) {
          seq++; eid++;
          insBatch.run(`b-${seq}`, 'ep1', seq, `h-${seq}`, seq, memberId, 'exp', 1, 'applied', null, e.t);
          insEv.run(eid, 'member', memberId, e.sess, 'exp', e.id, e.kind, e.run ?? null, e.src ?? 'game', e.t, e.t, e.play, seq, 'exp/1', JSON.stringify(e.d));
          if (Array.isArray(e.d?.tile) && e.d.tile.length >= 2) {
            const [tx, ty] = e.d.tile;
            insPlace.run(eid, memberId, 'world', tx, ty, 'd.tile', Math.floor(tx / 16), Math.floor(ty / 16), 'tile', seq);
          }
        }
      }
      db.prepare('INSERT INTO database_meta(id, world_id, generation_id, schema_version, active_catalog, committed_sequence, created_utc, ready) VALUES(1, ?, ?, 6, NULL, ?, 990, 1)')
        .run(worldId, 'gen-wiring-test', seq);
    } finally {
      db.close();
    }
  };

  for (const sqlMode of ['off', 'shadow', 'on']) {
    const isoDir = fs.mkdtempSync(path.join(T, `iso-${sqlMode}-`));
    const isoRoot = path.join(isoDir, 'AIPlayers');
    const isoLogs = path.join(isoDir, 'logs');
    fs.mkdirSync(isoLogs, { recursive: true });
    const isoC = path.join(isoRoot, W, 'claude');
    const isoG = path.join(isoRoot, W, 'gemini');
    fs.mkdirSync(isoC, { recursive: true });
    fs.mkdirSync(isoG, { recursive: true });
    const cEvs = [
      { id: 1, t: 995, play: 5, sess: 's1', kind: 'session_start', run: null, src: 'game', ents: [], d: { host: 'Lu' } },
      { id: 2, t: 1000, play: 10, sess: 's1', kind: 'goal_start', run: 'r1', src: 'game', ents: [], d: { key: 'take:CopperOre', source: 'llm:claude#1' } },
      { id: 3, t: 1005, play: 15, sess: 's1', kind: 'act', run: 'r1', src: 'game', ents: [], d: { v: 1, act: 'take', key: 'take:CopperOre', item: 'CopperOre', step_item: 'CopperOre', res: 'fail', why: '지목 상자 접근: 아는 길 없음', why_code: 'approach_no_path', tile: [42, 10], target: { type: 'chest', name: 'chest', where: 'chest:42,10' }, state: { way_id: 51, way_at: [42, 10] } } },
      { id: 4, t: 1010, play: 20, sess: 's1', kind: 'goal_end', run: 'r1', src: 'game', ents: [], d: { run: 'r1', key: 'take:CopperOre', outcome: 'blocked', t0: 1000, t1: 1010 } },
    ];
    const gEvs = [
      { id: 1, t: 995, play: 5, sess: 's1', kind: 'session_start', run: null, src: 'game', ents: [], d: { host: 'Lu' } },
    ];
    fs.writeFileSync(path.join(isoC, 'events.jsonl'), cEvs.map((e) => JSON.stringify(e)).join('\n') + '\n');
    fs.writeFileSync(path.join(isoC, 'exp_state.json'), JSON.stringify({ play: 20 }));
    fs.writeFileSync(path.join(isoC, 'known.json'), JSON.stringify({ seenId: [], heldId: [] }));
    fs.writeFileSync(path.join(isoG, 'events.jsonl'), gEvs.map((e) => JSON.stringify(e)).join('\n') + '\n');
    fs.writeFileSync(path.join(isoG, 'exp_state.json'), JSON.stringify({ play: 20 }));
    fs.writeFileSync(path.join(isoG, 'known.json'), JSON.stringify({ seenId: [], heldId: [] }));
    buildRealMemoryDb(path.join(isoRoot, W, 'memory.sqlite'), W, { claude: cEvs, gemini: gEvs });

    let claudeStarted, releaseClaude;
    const claudeGate = new Promise((r) => { claudeStarted = r; });
    const claudeResume = new Promise((r) => { releaseClaude = r; });
    let claudeRowsBefore = null, claudeRowsAfter = null;
    let claudeCallN = 0, geminiCallN = 0;
    let claudeRecallTurn = '', geminiRecallTurn = '';
    const busy = new Set();
    const fr = createFailRecheck({ logsDir: isoLogs });
    const frWrapped = {
      on: (m) => fr.on(m),
      takeCarried: (k, o) => fr.takeCarried(k, o),
      carried: (k, o) => fr.carried(k, o),
      resultChain: (o) => fr.resultChain(o),
      async run(args) {
        if (args.member === 'claude') claudeRowsAfter = args.ctx.store.rows().map((r) => r.id);
        return fr.run(args);
      },
    };
    const memRead = sqlMode === 'off' ? null : {
      mode: () => sqlMode,
      compare: () => false,
      logsDir: isoLogs,
      state: new Map(),
    };
    const planLogs = [];
    const plan = createPlan({
      MEMBERS: { claude: { cli: 'claude', name: 'Claude' }, gemini: { cli: 'codex', name: 'Gemini' } },
      cfg: { prefetchTtlMin: 30, aiPlayers: isoRoot, memoryIndex: false, recall: true, recallBudget: { claude: 1, gemini: 1 } },
      call: async (member, brief, turn) => {
        if (member === 'claude') {
          claudeCallN++;
          if (claudeCallN === 1) {
            claudeStarted();
            await claudeResume;
            return { ok: true, ms: 5, detail: '', text: '{"decision":"recall","recall":[{"q":"goal","key":"g:take:CopperOre"},{"q":"find","text":"rotated"}],"why":"check"}' };
          }
          if (claudeCallN === 2) claudeRecallTurn = turn;
          const reask = turn.includes('지난 실패 사실');
          return { ok: true, ms: 5, detail: '', text: JSON.stringify({ decision: 'set', goal: reask ? { do: 'store', item: 'Wood' } : { do: 'store', item: 'Wood', where: 'chest:42,10' } }) };
        }
        geminiCallN++;
        if (geminiCallN === 1) {
          return { ok: true, ms: 5, detail: '', text: '{"decision":"recall","recall":[{"q":"goal","key":"g:take:CopperOre"},{"q":"find","text":"rotated"}],"why":"check"}' };
        }
        if (geminiCallN === 2) geminiRecallTurn = turn;
        const reask = turn.includes('지난 동료 실패 사실');
        return { ok: true, ms: 5, detail: '', text: JSON.stringify({ decision: 'set', goal: reask ? { do: 'store', item: 'Wood' } : { do: 'store', item: 'Wood', where: 'chest:42,10' } }) };
      },
      game: null,
      briefFor: () => 'brief',
      busy,
      preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) },
      log: (o) => planLogs.push(o),
      recallLog: () => {},
      lat: { claude: [], gemini: [] },
      p90Sec: () => 10,
      DEADLINE_SEC: 60,
      memRead,
      failRecheck: frWrapped,
      sceneRecord: createSceneRecord({ logsDir: isoLogs, cfg: { sceneRecord: true }, here: path.join(HERE, '..'), warn: () => {} }),
    });

    const pClaude = plan(makePlanBody({
      member: 'claude', world: W, report_id: 1, goal_rev: 1,
      report: { wake: { trigger: 'action_replan' }, timeline: [], state: { work: {}, body: { me: { hp: '100/100', tile: '0,0' } }, world: {} }, recent: {} },
      world_facts: worldFacts({ food: { hunger: 60 }, no_path_live: [[51, 42, 10]] }),
    }));
    await claudeGate;
    // Rotate claude/events.jsonl and append a new event while claude is mid-decision (busy)
    claudeRowsBefore = [1, 2, 3, 4];
    fs.renameSync(path.join(isoC, 'events.jsonl'), path.join(isoC, 'events-001.jsonl'));
    fs.writeFileSync(path.join(isoC, 'events.jsonl'), JSON.stringify({ id: 5, t: 1020, play: 25, sess: 's1', kind: 'chat', run: null, src: 'game', ents: [], d: { from: 'Lu', role: 'host', text: 'rotated' } }) + '\n');
    const gemRes = await plan(makePlanBody({
      member: 'gemini', world: W, report_id: 2, goal_rev: 1,
      report: { wake: { trigger: 'action_replan' }, timeline: [], state: { work: {}, body: { me: { hp: '100/100', tile: '0,0' } }, world: {} }, recent: {} },
      world_facts: peerWf,
    }));
    releaseClaude();
    const claudeRes = await pClaude;

    const sqlLog = jlf(path.join(isoLogs, 'memsql-read.jsonl'));
    const claudePlanLog = planLogs.find((x) => x.member === 'claude');
    const gemPlanLog = planLogs.find((x) => x.member === 'gemini');
    const claudeSql = sqlLog.filter((x) => x.member === 'claude');
    const gemSql = sqlLog.filter((x) => x.member === 'gemini');
    const sqlModeOk = sqlMode === 'off'
      ? (sqlLog.length === 0 && claudePlanLog.mem_src === undefined && gemPlanLog.mem_src === undefined)
      : sqlMode === 'shadow'
        ? (claudePlanLog.mem_src === 'file' && gemPlanLog.mem_src === 'file'
          && claudeSql.length === 1 && !claudeSql[0].fallback && claudeSql[0].cmp?.mismatch === 0 && claudeSql[0].cmp?.g1?.common === 4
          && gemSql.length === 1 && !gemSql[0].fallback && gemSql[0].cmp?.mismatch === 0 && gemSql[0].cmp?.g1?.common === 1)
        : (claudePlanLog.mem_src === 'db' && gemPlanLog.mem_src === 'db'
          && claudeSql.length === 1 && claudeSql[0].src === 'db' && !claudeSql[0].fallback
          && gemSql.length === 1 && gemSql[0].src === 'db' && !gemSql[0].fallback);
    const recallUnpolluted = geminiRecallTurn.includes('g:take:CopperOre: 기록 없음') && !geminiRecallTurn.includes('시도 1') && !geminiRecallTurn.includes('지목 상자 접근')
      && claudeRecallTurn.includes('g:take:CopperOre: 시도 1') && !claudeRecallTurn.includes('Lu: rotated');
    const noMemdbNote = !('memdb_note' in claudeRes.out) && !('memdb_note' in gemRes.out);
    ok(claudeRes.out.ok && gemRes.out.ok
      && isDeepStrictEqual(claudeRowsAfter, claudeRowsBefore)
      && gemPlanLog?.fail_recheck?.reasked === true && gemPlanLog.fail_recheck.peer_groups === 1
      && sqlModeOk && recallUnpolluted && noMemdbNote,
      `concurrent rotation & real SQLite memSqlRead=${sqlMode}: rows=${JSON.stringify(claudeRowsAfter)}, mem_src=${claudePlanLog?.mem_src}/${gemPlanLog?.mem_src}, sqlLog=${claudeSql.length}/${gemSql.length}, recallClean=${recallUnpolluted}, noNote=${noMemdbNote}`,
      JSON.stringify({ claudeSql, gemSql, claudeMemSrc: claudePlanLog?.mem_src, gemMemSrc: gemPlanLog?.mem_src, claudeNote: claudeRes.out.memdb_note, gemNote: gemRes.out.memdb_note }));
  }
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} FAIL RECHECK WIRING CHECKS OK`);
process.exit(fails ? 1 : 0);
