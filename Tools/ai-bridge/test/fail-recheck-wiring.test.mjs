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
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual } from 'node:util';
import { presentOne, records, staleOf } from '../fail-recheck.mjs';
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
  const rid = +(turn.match(/보고 번호 (\\d+)/) || [])[1], fail = turn.includes('지난 실패 사실 — 앞선 답의 단계'), role = turn.includes('역할 검수 결과');
  fs.appendFileSync(${JSON.stringify(path.join(T, 'calls.jsonl'))}, JSON.stringify({ member, rid, fail, role, sec, turn }) + '\\n');
  const j = (o) => ({ ok: true, text: JSON.stringify({ for: { report: rid, goal_rev: 1 }, ...o }), ms: 20, detail: '', usage: { input: 1, output: 1 } });
  const FARM = ${JSON.stringify(FARM)}, RECT = ${JSON.stringify(RECT)};
  if (rid >= 901 && rid <= 903) return j({ decision: 'set', goal: { do: 'smelt', mode: 'put', item: 'CopperBar', count: 1, where: 'station:Furnace@3,-7' } });
  if (rid === 10) return role ? j({ decision: 'set', goal: RECT, say: '흙 밭에 심을게' })
    : fail ? j({ decision: 'set', goal: RECT, say: '흙 밭에 심을게', standing: [{ order_id: 1, kind: 'role', text: '기지 설계를 맡는다' }] })
    : j({ decision: 'set', goal: FARM, say: '원기베리 심을게!', standing: [{ order_id: 1, kind: 'role', text: '기지 설계를 맡는다' }] });
  if (rid === 20) return j({ decision: 'set', goal: RECT, say: '흙 밭에 심을게' });
  return j({ decision: 'set', goal: FARM, say: '원기베리 심을게!' });
}`);
fs.writeFileSync(path.join(T, 'checker.mjs'), `
export default async function () { return { ok: true, ms: 30, text: JSON.stringify({ verdict: '불가능', can: '', why: '별도 LLM 호출이 정한다' }) }; }`);

const PORT = 8397, LOGS = path.join(T, 'logs');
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
const host = (text) => ({ trigger: 'host_said', host_order: { id: 1, text, ago_s: 2, state: '받음' }, host_orders_open: [] });
const rep = (rid, report = {}) => makePlanBody({ member: 'claude', world: W, report_id: rid, goal_rev: 1, report: { trigger: 'action_replan', me: { hp: '100/100', tile: '-6,-9' }, last_answer_rejected: null, ...report } });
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
  ok(p.fail_recheck?.groups === 1 && p.fail_recheck.reasked && p.fail_recheck.reask_ok && p.fail_recheck.changed === true && p.fail_recheck.kept_place === false && p.calls.length === 3 && p.calls[1].fail_reask === true && p.calls[2].role_reask === true && p.role_check?.reasked,
    'plan.jsonl: fail_recheck and role_check, the calls marked', JSON.stringify(p.fail_recheck));
  const f = jl('fail-recheck.jsonl').at(-1);
  ok(f && f.report_id === 10 && f.groups[0].chain.fixed === 113 && f.went === true, 'logs/fail-recheck.jsonl: one line with the group and its chain');
}

console.log('2. not asked: the place where it was done, every pick asked again');
{
  const a = await ask(20);
  ok(a.cs.length === 1 && !pl(20).fail_recheck && a.out.answer.goal.where === 'rect:-18,-5,-12,1', 'an answer at rect:-18,-5,-12,1: one call, no fail_recheck field');
  const b = await ask(30), c = await ask(31);
  ok(b.cs.length === 2 && c.cs.length === 2 && b.cs[1].fail && c.cs[1].fail, 'where farm again: asked again in each decision (no cap)');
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
  await post({ ...rep(901, { me: { tile: '-37,-7' }, trigger: 'goal_stalled', goal: { text: 'smelt CopperBar 1 ' + where + ' mode=put' }, why_ended: '막힘 — ' + why }), world_facts: wf });
  await post({ ...rep(902, { me: { tile: '-90,0' } }), world_facts: wf });
  await post(rep(903));
  const f = jl('fail-recheck.jsonl').find(x => x.report_id === 901);
  ok(f?.not_asked === 'present' && f.groups[0].ids[0] === 9002 && pl(901).calls.length === 1, 'facility immediate report suppresses re-ask');
  ok(pl(902).calls.length === 2 && pl(902).calls[1].fail_reask && !calls().find(x => x.rid === 902).turn.includes('no_path_live') &&
    pl(903).calls.length === 1 && !pl(903).fail_recheck, 'v3 evidence from this report only, even outside window');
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
    trigger: 'goal_stalled',
    why_ended: '막힘(된 칸 0/6) · 방금 — 안 된 칸 (-6,-10) (-5,-10) (-7,-10) 외 3칸 · 근거: 범위 다 봄 — mode plant',
    last_ended: { text: '밭 가꾸기(일구기·심기·물 주기·거두기) · mode=plant · item=HeartBerrySeed · where=rect:-6,-10,-5,-10' },
  };
  const a = await ask(45, blockedRep);
  const t0 = a.cs[0]?.turn || '';
  ok(a.out.ok && t0.includes('끝난 농사 막힘 결과와 이어진 호스트 말 사슬') && t0.includes('바로잡아 성공으로 이어진 말') && !t0.includes('[r:e189d933.126]'),
    'blocked farm report (standalone Korean AIGoalText): host chain attached on turn 0 without internal run keys', t0.slice(-700));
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
  ok(cases.length === 18, 'F7 uses the real game graph (KG_DATA) for the tile and area decisions');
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
    return (await front.run({ member, world, name: 'Claude', reportId: 78, report, ctx, goalFacts: goalFrom(report), farmSummaries: [] })).block;
  }
  const plain = await atLimit(40000, false), max = plain.length, expanded = await atLimit(40000);
  ok(max > 1000 && plain.includes('[e:545]') && !plain.includes('x=14 y=-7') && expanded.includes('x=14 y=-7') && expanded.length > max,
    'F7: a fresh success expands the when result beyond the original exact limit');
  ok(await atLimit(max) === plain && await atLimit(max + 1) === plain, 'F7: the original failure and all rows survive at the limit and one above');
  const below = await atLimit(max - 1);
  ok(!below.includes('[e:545]') && below.includes('줄임:') && below.length < max, 'F7: one below the limit, the absent failure stays absent');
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
      const visible = [68, 71, 75, 76].includes(rid);
      const key = 'farm.' + goal.mode + '|' + (goal.item || '') + '|' + goal.where;
      const phrase = area.synthetic ? '수확 2칸' : '심기 RootSeed 2칸';
      const progress = turn.split('\n').find(l => l.includes(`[r:${run}]`) && l.includes(phrase));
      ok(turn.includes(area.evidence) && !!progress === (rid !== 66) && (scene.entry || !progress?.includes('x='))
        && !/[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}|■/.test(turn),
        `F7 #${rid}: report evidence and only the requested progress reach the member`, turn.slice(-1500));
      if (rid === 68 || rid === 69) ok(cut ? auto.count_cut === 1 && !turn.includes('[e:545]') : turn.includes('[e:545]') && turn.includes('farm.plant RootSeed 막힘'),
        `F7 #${rid}: the actual area failure ${cut ? 'was cut' : 'is present'}`);
      if (direct) ok(!first.includes(phrase) && turn.slice(first.length).includes(phrase), 'the item came from direct recall');
      if (scene.prefetch) ok(log.prefetch_used && first.includes('prefetched (') && first.includes(phrase), 'the item came from the previous decision’s prefetch');
      if (scene.entry) ok(auto.entry_cut > 0 && progress?.includes('…(이 항목'), 'the success summary is itself partially cut', progress);
      if (scene.safe) ok(auto.safe_cut && first.includes('…(줄임:'), 'the overall front cap was applied');
      if (rid === 71 || rid === 75) ok(count(turn, phrase) >= 2 && (rid === 71 ? turn.includes(source.body.report.host_order.text) : turn.includes('[e:547]')),
        'a host quote identical to the generated progress remains evidence');
      if (rid === 76) ok(turn.includes('[e:546]') && turn.includes('farm:RootSeed'), 'the existing goal key remains evidence');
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
      const row = scene.store().row(540), failure = { row, live: [[x, y, row.state.tileset]] };
      ok(!presentOne(turn, failure) && presentOne(turn.replace('x=15 y=-7', 'tile:15,-7'), failure), '541 alone plus a comma-pair success would falsely hide 540');
    }
  }
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} FAIL RECHECK WIRING CHECKS OK`);
process.exit(fails ? 1 : 0);
