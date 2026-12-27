// nonspeech-observe.test.mjs — the judge of 비발화 근거 관측 on fixed inputs (design 9절 1단계: s015 → report_defect /
// memory_only, a station only in goal_now.where → first_input, S11-like b2, periodic orders), plus: the name-only false
// positive, both wordings of the chest-missing fact line, the budget, the connection boundary (session_end), the switch
// and the SQLite module only on memsql.on. Every input is deep-frozen: a write into it throws and shows as err.
// No game, no KG data, no CLI: a small fake game graph. Run: node test/nonspeech-observe.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { MemIndex } from '../memgraph.mjs';
import { idxState, connsOf, orderGroups, blockedTakes, observe, createNsObserve, deepFreeze, reportLines, pairsOf, cueA, gearRoles, LOG_FILE, MARK, MARK_OFF } from '../nonspeech-observe.mjs';
import { s015Report, s015Memory, ev, NOW_UNIX } from './nsobs-fixture.mjs';
import { lastJoinHint } from '../lastjoin.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

// the fake game graph: ids as in a real one are not needed, only name <-> o:<id>
const NODES = {
  'o:4025': { name: 'SalvageAndRepairStation', ko: '분해 및 수리 작업대', alias: ['수리대', '분해대'] },
  'o:100': { name: 'InventoryChest', ko: '상자' },
  'o:1630': { name: 'CopperBar', ko: '구리 주괴' },
  'o:300': { name: 'Wood', ko: '나무' },
  'o:1001': { name: 'Fiber', ko: '섬유' },
  'o:4003': { name: 'CopperWorkbench', ko: '구리 작업대' },
};
const game = { nodes: NODES, byName: new Map(Object.entries(NODES).map(([k, n]) => [n.name, k])) };
const REPAIR = 4025;

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'nsobs-'));
let nDir = 0;
// a character folder AIPlayers/<world>/<member> with events.jsonl; team: {member: memory} written beside it
function makeCtx({ events = [], mem = null, team = {}, play = 1076.9 } = {}) {
  const world = path.join(T, `w${++nDir}`), dir = path.join(world, 'gemini');
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, 'events.jsonl'), events.length ? events.join('\n') + '\n' : '');
  for (const [m, mm] of Object.entries(team)) { fs.mkdirSync(path.join(world, m), { recursive: true }); fs.writeFileSync(path.join(world, m, 'memory.json'), JSON.stringify(mm)); }
  const idx = new MemIndex(dir, null).refresh();
  return { dir, idx, game, mem: mem && deepFreeze(mem), play };
}
const input = (report, ctx, extra = {}) => ({ member: 'gemini', world: 'w', reportId: 25, goalRev: 150, report: deepFreeze(report), sentReport: deepFreeze(extra.sentReport || report), facts: extra.facts || '', prefetched: '', search: extra.search ? deepFreeze(extra.search) : null, selLog: null, baseTurn: 'turn', ctx, nowSec: NOW_UNIX });
const scene = (line, s) => line.scenes.find((x) => x.scene === s);
const item = (line, s, id, f = () => true) => (scene(line, s).items || []).find((x) => x.id === id && f(x));

// ---- 1. s015: the repair station only in memory, placed by another member, absent from the mod's report
{
  const ctx = makeCtx({ events: [ev(1, 'session_start', 0)], mem: s015Memory(REPAIR) });
  const L0 = observe(input(s015Report(), ctx), { aReportFixed: false });
  const a3 = item(L0, 'a', 'a3');
  ok(L0.err === null, 's015: no error with every input frozen', L0.err);
  ok(a3?.status === 'report_defect' && L0.a_report_rule === 'pre_fix', `s015 pre_fix: a3 report_defect (${a3?.status})`);
  ok(a3?.keys[0]?.tile?.join() === '-1,-4' && a3.keys[0].src === 'own' && a3.keys[0].placed === false, 'keys[0]: own station at -1,-4, not placed by me', JSON.stringify(a3?.keys));
  ok(a3?.orig_report === 'absent' && a3.orig_absent_others_placed === true && a3.where.length === 0, 'orig_report absent, orig_absent_others_placed true, no first-input line');
  ok(scene(L0, 'b').cue === null && scene(L0, 'c').cue === null, 'b and c: not their cue (null)');
  const cue = scene(L0, 'a').cue;
  ok(cue?.held === true && cue.spare_ok === true && cue.worn_kind === 'tool' && cue.slots[0].pct === 20 && cue.slots[0].item === 'CopperMiningPick', 'a cue: held, spare_ok (WoodMiningPick 41%), tool, 20%', JSON.stringify(cue));
  const L1 = observe(input(s015Report(), ctx), { aReportFixed: true });
  ok(item(L1, 'a', 'a3')?.status === 'memory_only' && L1.a_report_rule === 'post_fix' && item(L1, 'a', 'a3').orig_absent_others_placed === true, 'aReportFixed: the same case counts as memory_only (post_fix), orig_absent_others_placed still true');
  // my own station left out of the report is not the IsCraftStation defect: memory_only even before the fix
  const ctxMine = makeCtx({ events: [ev(1, 'session_start', 0)], mem: s015Memory(REPAIR, { stationPlaced: [1] }) });
  ok(item(observe(input(s015Report(), ctxMine), { aReportFixed: false }), 'a', 'a3')?.status === 'memory_only', 'own placed station missing: memory_only also in pre_fix');
  // in a team mate's memory only
  const ctxTeam = makeCtx({ events: [ev(1, 'session_start', 0)], mem: s015Memory(REPAIR, { stationId: [], stationXY: [], stationSeen: [], stationPlaced: [] }), team: { gpt: s015Memory(REPAIR, { stationPlaced: [1] }) } });
  const t3 = item(observe(input(s015Report(), ctxTeam), {}), 'a', 'a3');
  ok(t3?.status === 'team_memory' && t3.team?.[0]?.member === 'gpt', `only in gpt's memory: team_memory (${t3?.status})`);
}

// ---- 2. the station in goal_now.where → first_input; a name without a tile is not
{
  const ctx = makeCtx({ events: [ev(1, 'session_start', 0)], mem: s015Memory(REPAIR) });
  const r = s015Report({ state: { work: { goal_now: { text: '수리하기', by: 'me', where: 'station:SalvageAndRepairStation@-1,-4' } } } });
  const a3 = item(observe(input(r, ctx), {}), 'a', 'a3');
  ok(a3?.status === 'first_input' && a3.where[0]?.line === 'state.work.goal_now.where', `goal_now.where: first_input at state.work.goal_now.where (${a3?.status} ${a3?.where?.[0]?.line})`);
  // the name only (can_do.gather), no memory: never first_input (the false-positive guard)
  const ctx0 = makeCtx({ events: [ev(1, 'session_start', 0)], mem: s015Memory(REPAIR, { stationId: [], stationXY: [], stationSeen: [], stationPlaced: [] }) });
  const n0 = item(observe(input(s015Report(), ctx0), {}), 'a', 'a3');
  ok(n0?.status === 'nowhere' && n0.where.length === 0, `the name in can_do.gather only: nowhere, not first_input (${n0?.status})`);
  // in view: in_view mark; maintain_options by the alias 수리대 and "@x,y"
  const rv = s015Report({ state: { world: { can_do: { gather: [], stations_in_view: ['station:SalvageAndRepairStation@-1,-4'] } } } });
  const v = item(observe(input(rv, ctx), {}), 'a', 'a3');
  ok(v?.status === 'first_input' && v.where[0]?.in_view === true, 'stations_in_view: first_input with in_view');
  const rm = s015Report({ state: { body: { maintain_options: ['①수리 ScrapPart 3(수리대 @-1,-4, 게임 비용) · 가진 ScrapPart 가방 0·상자 몫 3·무덤 0 → 충분'] } } });
  const m = item(observe(input(rm, ctx), {}), 'a', 'a3');
  ok(m?.status === 'first_input' && m.where[0]?.line === 'state.body.maintain_options#0', `maintain_options by the alias: first_input (${m?.where?.[0]?.line})`);
  // "81/400, 20%" is not a coordinate pair
  ok(pairsOf('닳음(내구도 81/400, 20%) · 1.5,2.5').length === 0 && pairsOf('station:X@-1,-4 (2,0) 타일 1, 52').length === 3, 'coordinate pairs: not "81/400, 20%" nor decimals; "@-1,-4", "(2,0)", "1, 52" yes');
  const rl = reportLines({ state: { work: { goal_now: { where: 'w' }, plan: { next: ['a', 'b'] } }, body: { me: { bag: { CopperBar: 3 } } } } });
  ok(rl.map((l) => l.at).join() === 'state.work.goal_now.where,state.work.plan.next#0,state.work.plan.next#1,state.body.me.bag.CopperBar' && rl[3].text === 'CopperBar: 3', `reportLines: key paths, one line per list item, the key in a field line (${rl.map((l) => l.at).join()})`);
  const rlExpObj = reportLines({
    state: {
      work: {
        expedition: {
          at: '15,-4',
          near: ['Wood(큰 뿌리) 6곳(최소 3칸, 대표 16,-7)', 'WallDirtBlock 4곳(최소 1칸)'],
          limits: [{ order: 1, item: 'CopperOre', acquired: 0, max: 15 }],
        },
      },
    },
  });
  ok(rlExpObj.map((l) => l.at).join() === 'state.work.expedition.at,state.work.expedition.near#0,state.work.expedition.near#1,state.work.expedition.limits#0'
    && rlExpObj[0].text === 'at: 15,-4'
    && rlExpObj[1].text === 'Wood(큰 뿌리) 6곳(최소 3칸, 대표 16,-7)'
    && rlExpObj[3].text.includes('"CopperOre"'),
    `reportLines: object state.work.expedition expands at, near#i, limits#i (${rlExpObj.map((l) => l.at).join()})`);
  const rlExpStr = reportLines({ state: { work: { expedition: '원정: x; 마지막 현장 관측(1,2) A / B' } } });
  ok(rlExpStr.map((l) => l.at).join() === 'state.work.expedition~0,state.work.expedition~1,state.work.expedition~2',
    `reportLines: legacy string state.work.expedition still splits (${rlExpStr.map((l) => l.at).join()})`);
}

// ---- 3. S11-like (b): a T1 chest line, and two blocked takes of that tile: no_place by a path cause, no_source
{
  const events = [
    ev(1, 'session_start', 0),
    ev(2, 'plan_result', 100, { result: 'accepted', report: 13, decision: 'set', goal: 'take CopperBar 8 chest:-2,0 → craft CopperAnvil 1 station:CopperWorkbench@-1,-2' }, { src: 'llm' }),
    ev(3, 'goal_end', 110, { run: 's1.1', sess: 's1', key: 'take:CopperBar', kind: 'take', item: 'CopperBar', count: 8, source: 'llm', source_raw: 'llm:gemini#13', outcome: 'blocked', cls: 'no_place', cause: '실행기 막힘: 기지로 갈 방법이 없음', secs: 3 }, { run: 's1.1' }),
    ev(4, 'plan_result', 200, { result: 'accepted', report: 14, decision: 'set', goal: 'take CopperBar 8 chest:InventoryChest@-2,0' }, { src: 'llm' }),
    ev(5, 'goal_end', 210, { run: 's1.2', sess: 's1', key: 'take:CopperBar', kind: 'take', item: 'CopperBar', count: 8, source: 'llm', source_raw: 'llm:gemini#14', outcome: 'blocked', cls: 'no_source', cause: '실행기 막힘: 꺼낼 상자 없음(아는 상자에 그 품목이 없고 열어 볼 상자도 없음)', secs: 2 }, { run: 's1.2' }),
  ];
  const mem = { chestId: [100, 100], chestXY: [-2, 0, -5, 3], chestOpened: [NOW_UNIX - 900, NOW_UNIX - 800], chestItems: [0, 1630, 24, 1, 1630, 3, 1, 1001, 5], stationId: [], stationXY: [] };
  const ctx = makeCtx({ events, mem });
  const r = s015Report({ wake: { trigger: 'goal_done' }, state: { body: { me: { hand: '', tile: '0,0' }, inventory_actions: { bag_slots: [] } }, world: { chests: ['InventoryChest (-2,0) 36칸, 공용 상자: 6분 전에 열었을 때 빈 칸 0/18, 든 것 CopperBar 24, Wood 64'] }, work: { plan: { step: 1, of: 2, now: 'take CopperBar 3 chest:-5,3', next: [] } } } });
  const search = { trees: [{ k: 'o:1630', q: 8, have: 0, chest: { total: 24, parts: [{ i: 0, n: 24, at: '-2,0' }] }, d: 0, lack: 0, state: 'chest', top: { from: 'x' } }], holds: [], lack: ['Fiber'] };
  const factsA = '프로그램이 찾아 넣은 사실:\n- 모드가 모자란다고 본 재료 섬유(Fiber): 2개 부족 · 아는 상자 없음';
  const factsB = '프로그램이 찾아 넣은 사실:\n- 모드가 모자란다고 본 재료 섬유(Fiber): 2개 부족 · 열어 본 상자·기지 상자 표에는 없음';
  const L = observe(input(r, ctx, { search, facts: factsA }), {});
  ok(L.err === null && scene(L, 'a').cue === null, 'S11: no error; no worn gear → a cue null', L.err);
  const b1 = item(L, 'b', 'b1', (x) => x.src === 'T1'), b2 = item(L, 'b', 'b2', (x) => x.src === 'T1');
  ok(b1?.status === 'first_input' && b1.where.some((w) => w.line === 'state.world.chests#0'), `T1 b1: first_input in state.world.chests#0 (${b1?.status} ${JSON.stringify(b1?.where)})`);
  ok(b2?.status === 'memory_only' && b2.later.length === 2 && b2.later.filter((x) => x.path).length === 1 && b2.later.find((x) => x.path)?.kind === 'goal_blocked:no_place', `T1 b2: only the no_place path cause counts (${b2?.status}, ${JSON.stringify(b2?.later?.map((x) => [x.kind, x.path]))})`);
  const t2 = item(L, 'b', 'b1', (x) => x.src === 'T2');
  ok(t2?.status === 'memory_only' && t2.key.tile.join() === '-5,3' && t2.mem?.n === 3, `T2 (plan.now take chest:-5,3, not in the report): b1 memory_only (${t2?.status})`);
  ok(item(L, 'b', 'b2', (x) => x.src === 'T2')?.status === 'unsupported', 'T2 b2 with no record either way: unsupported (Player.log is counted outside)');
  const t3 = item(L, 'b', 'b1', (x) => x.src === 'T3');
  ok(t3?.status === 'memory_only' && t3.key.item === 'Fiber' && t3.keys[0]?.tile.join() === '-5,3', `T3 Fiber lacking, chest contents not in the report, memory has it: memory_only (${t3?.status})`);
  const LB = observe(input(r, ctx, { search, facts: factsB }), {});
  const strip = (l) => JSON.stringify(scene(l, 'b'));
  ok(strip(L) === strip(LB), 'both wordings of the missing-chest fact line ("아는 상자 없음" / basestock e73225f7 "열어 본 상자·기지 상자 표에는 없음") judge the same');
  // the path failure in the first input
  const rp = { ...r, timeline: [{ kind: 'event', text: 'BASE: 상자 (-2,0)로 가는 길 없음' }] };
  ok(item(observe(input(rp, ctx, { search }), {}), 'b', 'b2', (x) => x.src === 'T1')?.status === 'first_input', 'a first-input line with the tile and a path word: b2 first_input');

  // chest_no_way always counts as a path block even without PATH_RE wording; bag_no_room, share_short, chest_unknown never count even with PATH_RE wording.
  const clsEvents = [
    ev(1, 'session_start', 0),
    ev(2, 'plan_result', 100, { result: 'accepted', report: 21, decision: 'set', goal: 'take CopperBar 2 chest:-2,0' }, { src: 'llm' }),
    ev(3, 'goal_end', 110, { run: 's1.21', sess: 's1', key: 'take:CopperBar', kind: 'take', item: 'CopperBar', count: 2, source: 'llm', source_raw: 'llm:gemini#21', outcome: 'blocked', cls: 'chest_no_way', cause: '상자 접근 실패', secs: 1 }, { run: 's1.21' }),
    ev(4, 'plan_result', 120, { result: 'accepted', report: 22, decision: 'set', goal: 'take CopperBar 2 chest:-2,0' }, { src: 'llm' }),
    ev(5, 'goal_end', 130, { run: 's1.22', sess: 's1', key: 'take:CopperBar', kind: 'take', item: 'CopperBar', count: 2, source: 'llm', source_raw: 'llm:gemini#22', outcome: 'blocked', cls: 'bag_no_room', cause: '받을 방법이 없음', secs: 1 }, { run: 's1.22' }),
    ev(6, 'plan_result', 140, { result: 'accepted', report: 23, decision: 'set', goal: 'take CopperBar 2 chest:-2,0' }, { src: 'llm' }),
    ev(7, 'goal_end', 150, { run: 's1.23', sess: 's1', key: 'take:CopperBar', kind: 'take', item: 'CopperBar', count: 2, source: 'llm', source_raw: 'llm:gemini#23', outcome: 'blocked', cls: 'share_short', cause: '길 없음이라 몫 부족', secs: 1 }, { run: 's1.23' }),
    ev(8, 'plan_result', 160, { result: 'accepted', report: 24, decision: 'set', goal: 'take CopperBar 2 chest:-2,0' }, { src: 'llm' }),
    ev(9, 'goal_end', 170, { run: 's1.24', sess: 's1', key: 'take:CopperBar', kind: 'take', item: 'CopperBar', count: 2, source: 'llm', source_raw: 'llm:gemini#24', outcome: 'blocked', cls: 'chest_unknown', cause: '경로 없음 미확인', secs: 1 }, { run: 's1.24' }),
    ev(10, 'plan_result', 180, { result: 'accepted', report: 25, decision: 'set', goal: 'take CopperBar 2 chest:-2,0' }, { src: 'llm' }),
    ev(11, 'goal_end', 190, { run: 's1.25', sess: 's1', key: 'take:CopperBar', kind: 'take', item: 'CopperBar', count: 2, source: 'llm', source_raw: 'llm:gemini#25', outcome: 'blocked', cls: 'boss_firepower', cause: '길 없음 보스 화력 부족', secs: 1 }, { run: 's1.25' }),
    ev(12, 'plan_result', 200, { result: 'accepted', report: 26, decision: 'set', goal: 'take CopperBar 2 chest:-2,0' }, { src: 'llm' }),
    ev(13, 'goal_end', 210, { run: 's1.26', sess: 's1', key: 'take:CopperBar', kind: 'take', item: 'CopperBar', count: 2, source: 'llm', source_raw: 'llm:gemini#26', outcome: 'blocked', cls: 'boss_defeat', cause: '길 없음 보스 패배', secs: 1 }, { run: 's1.26' }),
    ev(14, 'plan_result', 220, { result: 'accepted', report: 27, decision: 'set', goal: 'take CopperBar 2 chest:-2,0' }, { src: 'llm' }),
    ev(15, 'goal_end', 230, { run: 's1.27', sess: 's1', key: 'take:CopperBar', kind: 'take', item: 'CopperBar', count: 2, source: 'llm', source_raw: 'llm:gemini#27', outcome: 'blocked', cls: 'boss_missing', cause: '경로 없음 보스 못 찾음', secs: 1 }, { run: 's1.27' }),
    ev(16, 'plan_result', 240, { result: 'accepted', report: 28, decision: 'set', goal: 'take CopperBar 2 chest:-2,0' }, { src: 'llm' }),
    ev(17, 'goal_end', 250, { run: 's1.28', sess: 's1', key: 'take:CopperBar', kind: 'take', item: 'CopperBar', count: 2, source: 'llm', source_raw: 'llm:gemini#28', outcome: 'blocked', cls: 'boss_unsupported', cause: '경로 없음 미지원 보스', secs: 1 }, { run: 's1.28' }),
  ];
  const clsRows = blockedTakes(makeCtx({ events: clsEvents, mem }).idx).get('-2,0') || [];
  const pathKinds = clsRows.filter((x) => x.path).map((x) => x.kind);
  ok(clsRows.length === 8 && pathKinds.length === 1 && pathKinds[0] === 'goal_blocked:chest_no_way',
    `b2 cls classification: chest_no_way is path without PATH_RE; non-path and boss_* classes excluded (${JSON.stringify(clsRows.map((x) => [x.kind, x.path]))})`);
}

// ---- 4. periodic (c): old records (no session_end: connections by session_start)
{
  const long = '구리 광석을 '.repeat(30).trim();   // over 160 characters
  const cut = long.slice(0, 160) + '…';
  const events = [
    ev(1, 'session_start', 0, {}, { sess: 'A' }),
    ev(2, 'order', 10, { text: '나무 모아 와', was: '받음', now: '미룸' }, { sess: 'A', src: 'llm' }),
    ev(3, 'session_start', 0, {}, { sess: 'B' }),
    ev(4, 'order', 20, { text: '기지 지켜', was: '받음', now: '미룸' }, { sess: 'B', src: 'llm' }),
    ev(5, 'order', 30, { text: '상자 정리해', was: '받음', now: '따름' }, { sess: 'B', src: 'llm' }),
    ev(6, 'order', 40, { text: '상자 정리해', was: '따름', now: '끝남' }, { sess: 'B', src: 'llm' }),
    ev(7, 'order', 50, { text: cut, was: '받음', now: '따름' }, { sess: 'B', src: 'llm' }),
  ];
  const ctx = makeCtx({ events, mem: { stationId: [] } });
  const r = s015Report({ wake: { trigger: 'periodic' }, state: { body: { me: { hand: '', tile: '0,0' }, inventory_actions: { bag_slots: [] } }, work: { host_orders: [{ id: 3, text: long, ago_s: 5, state: '따름', active: true }] } } });
  const L = observe(input(r, ctx), {});
  const same = scene(L, 'c').items.filter((x) => x.id === 'c1' && x.session === 'same'), prev = scene(L, 'c').items.filter((x) => x.id === 'c1' && x.session === 'prev');
  ok(L.err === null && scene(L, 'c').cue?.periodic === true && L.conn?.by === 'session_start', 'periodic cue; connections by session_start (no session_end in the record)', L.err);
  ok(same.length === 2 && same.find((x) => x.key === '기지 지켜')?.status === 'memory_only', `same connection: 기지 지켜 open and not in the report → memory_only (${JSON.stringify(same.map((x) => [x.key.slice(0, 8), x.status]))})`);
  ok(same.find((x) => x.key.startsWith('구리'))?.status === 'first_input', 'the 160-character cut order matches the full report text by its start: first_input');
  ok(!same.some((x) => x.key === '상자 정리해'), 'an order that ended (끝남) is not a target');
  ok(prev.length === 1 && prev[0].key === '나무 모아 와' && prev[0].end === 'unclosed' && prev[0].sessions_since === 1, `earlier connection: open with no closing record → unclosed (${JSON.stringify(prev)})`);
  ok(item(L, 'c', 'c2')?.status === 'first_input', 'c2: the report plan has a step → first_input');
}

// ---- 4b. connection boundary by session_end: a rejoin in the same process keeps sess (AIExperience.cs:76)
{
  const events = [
    ev(1, 'session_start', 0, {}, { sess: 'Z' }),
    ev(2, 'order', 5, { text: '구리 캐 와', was: '받음', now: '따름' }, { sess: 'Z', src: 'llm' }),   // killed game: never closed
    ev(3, 'session_start', 0, {}, { sess: 'A' }),
    ev(4, 'order', 10, { text: '돌 모아 와', was: '받음', now: '따름' }, { sess: 'A', src: 'llm' }),
    ev(5, 'order', 20, { text: '돌 모아 와', was: '따름', now: '접속끝', trigger: 'session_end' }, { sess: 'A' }),
    ev(6, 'session_end', 20, { reason: 'left the hosted game', report: 41, closed: 1, orders: [1] }, { sess: 'A' }),
    ev(7, 'order', 30, { text: '기지 지켜', was: '받음', now: '미룸' }, { sess: 'A', src: 'llm' }),   // the same sess after the rejoin
  ];
  const ctx = makeCtx({ events, mem: { stationId: [] } });
  const r = s015Report({ wake: { trigger: 'action_replan' }, state: { work: { goal_now: { text: '없음', by: 'none' }, plan: null }, body: { me: { hand: '', tile: '0,0' }, inventory_actions: { bag_slots: [] } } } });
  const L = observe(input(r, ctx), {});
  const c = scene(L, 'c').items;
  ok(L.conn?.by === 'session_end' && L.sess === 'A' && scene(L, 'c').cue?.no_goal === true, `no-goal cue; boundary by session_end, sess A kept (${JSON.stringify(L.conn)})`);
  ok(c.filter((x) => x.session === 'same').map((x) => x.key).join() === '기지 지켜', 'same connection = after the session_end: only 기지 지켜');
  const pe = c.find((x) => x.session === 'prev' && x.key === '돌 모아 와'), pu = c.find((x) => x.session === 'prev' && x.key === '구리 캐 와');
  ok(pe?.end === 'session_end' && pe.was === '따름' && pe.sessions_since === 1, `closed as 접속끝: prev, end session_end, was 따름 (${JSON.stringify(pe)})`);
  ok(pu?.end === 'unclosed' && pu.sessions_since === 2, `killed game: prev, end unclosed (${JSON.stringify(pu)})`);
  ok(item(L, 'c', 'c2')?.status === 'unsupported', 'c2 without a plan step: unsupported');
}

// ---- 5. the budget: what is left is lookup_error budget
{
  const ctx = makeCtx({ events: [ev(1, 'session_start', 0)], mem: s015Memory(REPAIR) });
  let t = 0;
  const L = observe(input(s015Report(), ctx), { budgetMs: 50, clock: () => (t += 100) });
  const a = scene(L, 'a');
  ok(a.cue?.held === true && a.items.length === 1 && a.items[0].id === 'a3' && a.items[0].status === 'lookup_error' && a.items[0].why === 'budget' && L.err === null, 'over the budget: the cue is still known, a3 itself is lookup_error budget (review F8)');
  ok(scene(L, 'b').cue === null && scene(L, 'c').cue === null, 'scenes that are not their cue stay null (not counted as errors)');
  // b over the budget: every target leaves b1 and (T1 / T2) b2 as lookup_error (review R12)
  let t2 = 0;
  const ctxB = makeCtx({ events: [ev(1, 'session_start', 0)], mem: { chestXY: [], chestItems: [] } });
  const rB = s015Report({ wake: { trigger: 'goal_done' }, state: { body: { me: { hand: '', tile: '0,0' }, inventory_actions: { bag_slots: [] } }, work: { plan: { step: 1, of: 1, now: 'take CopperBar 3 chest:-5,3', next: [] } } } });
  const LB = observe(input(rB, ctxB), { budgetMs: 50, clock: () => (t2 += 100) });
  ok(scene(LB, 'b').items.map((x) => `${x.id}:${x.status}`).join() === 'b1:lookup_error,b2:lookup_error', `b over the budget: b1 and b2 both lookup_error (${JSON.stringify(scene(LB, 'b').items)})`);
  // the per-index state is built before the budget starts (review R1): prep_ms apart from ms
  ok(typeof L.prep_ms === 'number' && typeof L.ms === 'number' && L.events === 1, 'prep_ms and ms apart, events counted');
}

// ---- 7. review F1 / R6: station tiles only attached to the name, keys only from structural fields
{
  const ctx0 = makeCtx({ events: [ev(1, 'session_start', 0)], mem: s015Memory(REPAIR, { stationId: [], stationXY: [], stationSeen: [], stationPlaced: [] }) });
  const r1 = s015Report({ timeline: [{ kind: 'my_decision', ago_s: 3, what: '수리대가 없어 (1,52)에서 채집 계속' }], state: { body: { maintain_options: ['아는 수리대 없음 — 만들기 ScrapPart 5, 작업대 @-1,-2'] } } });
  const x1 = item(observe(input(r1, ctx0), {}), 'a', 'a3');
  ok(x1?.status === 'nowhere' && x1.keys.length === 0 && x1.none_said === true, `"아는 수리대 없음 … @-1,-2" and "수리대가 없어 (1,52)": no key, nowhere (${x1?.status} ${JSON.stringify(x1?.keys)})`);
  const ctxM = makeCtx({ events: [ev(1, 'session_start', 0)], mem: s015Memory(REPAIR, { stationXY: [-1, -3] }) });
  ok(item(observe(input(r1, ctxM), {}), 'a', 'a3')?.status === 'report_defect', 'the same lines with the station at (-1,-3) in memory: still not first_input (report_defect)');
  // a fact line naming the station and another tile two lines on: not first_input (no window across lines)
  const facts = '프로그램이 찾아 넣은 사실:\n- 수리대가 필요함\n- 다른 것\n- 상자 (-1,-3)에 CopperBar 2';
  ok(item(observe(input(s015Report(), ctxM, { facts }), {}), 'a', 'a3')?.status === 'report_defect', 'name and tile on different fact lines: not first_input (review R6)');
  // a fact line with the tile attached to the name: first_input
  ok(item(observe(input(s015Report(), ctxM, { facts: '- 분해 및 수리 작업대 타일 -1,-3 (기억)' }), {}), 'a', 'a3')?.status === 'first_input', 'a fact line "분해 및 수리 작업대 타일 -1,-3": first_input');
}

// ---- 8. review F2 / F3 / F4: b2 by the chest's own segment, after its last opening, by connection
{
  const take = (id, play, report, goal, sess = 's1', extraT = {}) => ev(id, 'plan_result', play, { result: 'accepted', report, decision: 'set', goal }, { src: 'llm', sess, ...extraT });
  const end = (id, play, run, report, cls, cause, item = 'CopperBar', sess = 's1', extraT = {}) => ev(id, 'goal_end', play, { run, sess, key: `take:${item}`, kind: 'take', item, count: 1, source: 'llm', source_raw: `llm:gemini#${report}`, outcome: 'blocked', cls, cause, secs: 1 }, { run, sess, ...extraT });
  const r = (extra = {}) => s015Report({
    wake: { trigger: 'goal_done' },
    state: {
      body: { me: { hand: '', tile: '0,0' }, inventory_actions: { bag_slots: [] } },
      work: { plan: { step: 1, of: 1, now: 'take CopperBar 3 chest:-2,0', next: [] }, ...(extra.work || {}) },
      world: { ...(extra.world || {}) },
    },
  });
  // F2: the path word belongs to the other chest of the same team.base line
  const ctx2 = makeCtx({ events: [ev(1, 'session_start', 0)], mem: { chestXY: [-2, 0], chestOpened: [NOW_UNIX - 500], chestItems: [0, 1630, 5] } });
  const r2 = r({ world: { team: { base: ['chest:InventoryChest@-2,0 CopperBar 5 · chest:InventoryChest@-3,0 (길 없음)'] } } });
  ok(item(observe(input(r2, ctx2), {}), 'b', 'b2')?.status === 'unsupported', 'F2: "길 없음" on the (-3,0) segment does not make (-2,0) first_input');
  const r2b = r({ world: { team: { base: ['chest:InventoryChest@-2,0 CopperBar 5 (길 없음) · chest:InventoryChest@-3,0'] } } });
  ok(item(observe(input(r2b, ctx2), {}), 'b', 'b2')?.status === 'first_input', 'F2: on its own segment it does');
  // F3: a path block before the chest was opened again does not count; one after does; another item of the same chest too
  const opened = NOW_UNIX - 500;
  const evs3 = [ev(1, 'session_start', 0), take(2, 100, 5, 'take CopperBar 3 chest:-2,0'), end(3, 110, 's1.1', 5, 'no_place', '실행기 막힘: 기지로 갈 방법이 없음', 'CopperBar', 's1', { t: opened - 100 })];
  const ctx3 = makeCtx({ events: evs3, mem: { chestXY: [-2, 0], chestOpened: [opened], chestItems: [0, 1630, 5] } });
  const b3 = item(observe(input(r(), ctx3), {}), 'b', 'b2');
  ok(b3?.status === 'unsupported' && b3.later.length === 1 && b3.later[0].after_open === false && b3.later[0].counted === false, `F3: a block before the last opening is kept in later[] but not counted (${JSON.stringify(b3?.later)})`);
  const evs3b = [...evs3, take(4, 200, 6, 'take Wood 3 chest:-2,0'), end(5, 210, 's1.2', 6, 'no_place', '실행기 막힘: 기지로 갈 방법이 없음', 'Wood', 's1', { t: opened + 50 })];
  const b3b = item(observe(input(r(), makeCtx({ events: evs3b, mem: { chestXY: [-2, 0], chestOpened: [opened], chestItems: [0, 1630, 5] } })), {}), 'b', 'b2');
  ok(b3b?.status === 'memory_only' && b3b.later.some((x) => x.item === 'Wood' && x.counted), 'F3: a path block of another item from the same chest after the opening counts (the way is the chest\'s)');
  // F4: the same sess rejoined (session_end), report #5 again: the earlier connection's blocked run must not take the later plan's chest
  const evs4 = [ev(1, 'session_start', 0), take(2, 100, 5, 'take CopperBar 3 chest:9,9'), ev(3, 'session_end', 150, { reason: 'left' }),
    take(4, 200, 5, 'take CopperBar 3 chest:-2,0'), end(5, 210, 's1.1', 5, 'no_place', '실행기 막힘: 기지로 갈 방법이 없음', 'CopperBar', 's1', { t: NOW_UNIX - 10 })];
  // the run ended in the later connection: it is linked to that connection's #5 (-2,0), never to the earlier one's (9,9)
  const S4 = observe(input(r(), makeCtx({ events: evs4, mem: { chestXY: [-2, 0], chestOpened: [0], chestItems: [0, 1630, 5] } })), {});
  ok(item(S4, 'b', 'b2')?.later?.length === 1 && S4.conn.n === 1, `F4: linked by connection (${JSON.stringify(item(S4, 'b', 'b2')?.later)})`);
  // the earlier connection's run of its #5 (9,9) must not be put on the later connection's #5 (-2,0) (sess#report did)
  const evs4b = [ev(1, 'session_start', 0), take(2, 100, 5, 'take CopperBar 3 chest:9,9'), end(3, 110, 's1.1', 5, 'no_place', '실행기 막힘: 기지로 갈 방법이 없음', 'CopperBar', 's1', { t: NOW_UNIX - 100 }),
    ev(4, 'session_end', 150, { reason: 'left' }), take(5, 200, 5, 'take CopperBar 3 chest:-2,0')];
  ok((item(observe(input(r(), makeCtx({ events: evs4b, mem: { chestXY: [-2, 0], chestOpened: [0], chestItems: [0, 1630, 5] } })), {}), 'b', 'b2')?.later || []).length === 0, 'F4: the earlier connection\'s blocked run of #5 is not put on the later connection\'s #5 chest');
  // R5: an item the game graph does not know
  const r5 = r({ work: { plan: { step: 1, of: 1, now: 'take CoperBar 3 chest:-2,0', next: [] } } });
  ok(item(observe(input(r5, ctx2), {}), 'b', 'b1')?.status === 'lookup_error' && item(observe(input(r5, ctx2), {}), 'b', 'b1').why === 'unknown_item', 'R5: a misspelt take item is lookup_error unknown_item, not nowhere');
}

// ---- 9. joinorders: the join-end events handed back by idx.filtered() (its switch off) give the same connections and c1
{
  const evAll = [
    ev(1, 'session_start', 0, {}, { sess: 'A' }),
    ev(2, 'order', 10, { text: '돌 모아 와', was: '받음', now: '따름' }, { sess: 'A', src: 'llm' }),
    ev(3, 'order', 20, { text: '돌 모아 와', was: '따름', now: '접속끝', trigger: 'session_end' }, { sess: 'A' }),
    ev(4, 'session_end', 20, { reason: 'left', closed: 1 }, { sess: 'A' }),
    ev(5, 'order', 30, { text: '기지 지켜', was: '받음', now: '미룸' }, { sess: 'A', src: 'llm' }),
  ];
  const r = s015Report({ wake: { trigger: 'periodic' }, state: { body: { me: { hand: '', tile: '0,0' }, inventory_actions: { bag_slots: [] } } } });
  const onCtx = makeCtx({ events: evAll, mem: { stationId: [] } });
  // the switch-off index: the same file, the join-end lines left out of ev and given back by filtered() (raw lines, in order)
  const offCtx = makeCtx({ events: evAll, mem: { stationId: [] } });
  const raw = evAll.map((l) => JSON.parse(l)), joinEnd = raw.filter((e) => e.kind === 'session_end' || (e.kind === 'order' && e.d.trigger === 'session_end'));
  const keep = new Set(offCtx.idx.ev.filter((x) => !joinEnd.some((e) => e.id === x.id)));
  offCtx.idx.ev = offCtx.idx.ev.filter((x) => keep.has(x));
  offCtx.idx.filtered = () => joinEnd;
  const strip = (L) => JSON.stringify({ conn: L.conn, c: scene(L, 'c').items });
  const Lon = observe(input(r, onCtx), {}), Loff = observe(input(r, offCtx), {});
  ok(strip(Lon) === strip(Loff) && Lon.conn.by === 'session_end', `filtered() merged: the same connections and c1 either way (${strip(Loff).slice(0, 200)})`);
  // without filtered() (this branch, or an index that drops them): back to session_start alone
  const bare = makeCtx({ events: evAll.filter((l) => !/session_end/.test(l)), mem: { stationId: [] } });
  ok(observe(input(r, bare), {}).conn.by === 'session_start', 'no session_end and no filtered(): connections by session_start');
  // the lastjoin hint block in the prefetched lines carries the closed order: first_input
  const hint = '지난 접속에서 못 끝낸 호스트 지시(지시 아님, 다시 할지는 네가 정함):\n- "돌 모아 와" — 하던 중. 지난 접속이 약 5분 전에 끝나며 닫혔다';
  const Lh = observe({ ...input(r, onCtx), prefetched: hint }, {});
  ok(scene(Lh, 'c').items.find((x) => x.session === 'prev' && x.key === '돌 모아 와')?.status === 'first_input', 'the order in the join-end hint block (prefetched): first_input');
}

// ---- 9b. 반영 확인 N1: short instructions (5 letters or fewer) in the real hint block (lastjoin.mjs) are found too
{
  const evShort = [
    ev(1, 'session_start', 0, {}, { sess: 'A' }),
    ev(2, 'order', 10, { text: '기지 지켜', was: '받음', now: '따름', host: 'Luminous' }, { sess: 'A', src: 'llm' }),
    ev(3, 'order', 12, { text: '나 따라와', was: '받음', now: '미룸', host: 'Luminous' }, { sess: 'A', src: 'llm' }),
    ev(4, 'order', 20, { text: '기지 지켜', was: '따름', now: '접속끝', trigger: 'session_end', host: 'Luminous', id: 1, note: '' }, { sess: 'A' }),
    ev(5, 'order', 20, { text: '나 따라와', was: '미룸', now: '접속끝', trigger: 'session_end', host: 'Luminous', id: 2, note: '배고파서 미룸' }, { sess: 'A' }),
    ev(6, 'session_end', 20, { reason: 'left', closed: 2, orders: [1, 2] }, { sess: 'A' }),
    ev(7, 'session_start', 20, {}, { sess: 'B' }),
  ];
  const ctxS = makeCtx({ events: evShort, mem: { stationId: [] } });
  const onIdx = new MemIndex(ctxS.dir, null, { joinEnd: true }).refresh();
  const hintS = lastJoinHint({ ev: onIdx.ev, report: {}, nowSec: NOW_UNIX, hostName: 'Luminous' });
  const r = s015Report({ wake: { trigger: 'periodic' }, state: { body: { me: { hand: '', tile: '0,0' }, inventory_actions: { bag_slots: [] } } } });
  const prevOf = (L, k) => scene(L, 'c').items.find((x) => x.session === 'prev' && x.key === k);
  ok(hintS.log.given === true && hintS.block.includes('"기지 지켜"') && hintS.block.includes('"나 따라와"'), 'the real hint block carries both short instructions, quoted', hintS.block);
  const Ls = observe({ ...input(r, ctxS), prefetched: hintS.block }, {});
  ok(prevOf(Ls, '기지 지켜')?.status === 'first_input' && prevOf(Ls, '나 따라와')?.status === 'first_input', `N1: '기지 지켜' and '나 따라와' (5 letters) in the hint block: first_input (${prevOf(Ls, '기지 지켜')?.status} / ${prevOf(Ls, '나 따라와')?.status})`);
  const L0 = observe(input(r, ctxS), {});
  ok(prevOf(L0, '기지 지켜')?.status === 'memory_only' && prevOf(L0, '나 따라와')?.status === 'memory_only', 'without the block: memory_only');
  // a short instruction only inside other words, not quoted as its own: not found (no false first_input)
  const Lx = observe({ ...input(r, ctxS), prefetched: '- 기억: 기지 지켜야 할 때는 문을 닫는다\n- "나 따라와 줘" — 다른 말' }, {});
  ok(prevOf(Lx, '기지 지켜')?.status === 'memory_only' && prevOf(Lx, '나 따라와')?.status === 'memory_only', 'N1: unquoted or a longer quote is not the short instruction: memory_only');
}

// ---- 10. incremental per-index state (review R1): fed only the appended events, built again on a rebuild
{
  const ctx = makeCtx({ events: [ev(1, 'session_start', 0), ev(2, 'order', 10, { text: '나무', was: '받음', now: '따름' }, { src: 'llm' })], mem: { stationId: [] } });
  const r = s015Report({ wake: { trigger: 'periodic' }, state: { body: { me: { hand: '', tile: '0,0' }, inventory_actions: { bag_slots: [] } } } });
  const L1 = observe(input(r, ctx), {});
  fs.appendFileSync(path.join(ctx.dir, 'events.jsonl'), ev(3, 'order', 20, { text: '나무', was: '따름', now: '끝남' }, { src: 'llm' }) + '\n');
  ctx.idx.refresh();
  const L2 = observe(input(r, ctx), {});
  const snapshot = idxState(ctx.idx);
  ok(snapshot === idxState(ctx.idx) && snapshot.events === 3 && snapshot.rebuilds === ctx.idx.rebuilds && snapshot.built
    && connsOf(ctx.idx).cur === snapshot.seg && orderGroups(ctx.idx).length === snapshot.groups.size
    && blockedTakes(ctx.idx) === snapshot.blocked, 'index-only observation helpers preserve the incremental state and its results');
  ok(L1.events === 2 && L2.events === 3 && scene(L1, 'c').items.some((x) => x.key === '나무') && !scene(L2, 'c').items.some((x) => x.key === '나무'), 'appended events are fed: the order closed by the new event is no longer open');
}

// ---- 6. the switch, the log, the SQLite module unless memsql.off (the mod writes the database by default since 2026-11-25)
{
  const logs = path.join(T, 'logs'), aip = path.join(T, 'aip');
  fs.mkdirSync(logs, { recursive: true }); fs.mkdirSync(aip, { recursive: true });
  let imports = 0;
  const failImport = async () => { imports++; throw Object.assign(new Error('Cannot find module memdb.mjs'), { code: 'ERR_MODULE_NOT_FOUND' }); };
  const cfg = { aiPlayers: aip };
  const ns = createNsObserve({ cfg, logsDir: logs, importDb: failImport });
  ok(ns.on() === false, 'off by default');
  const configured = (nonSpeechObserve) => createNsObserve({ cfg: { aiPlayers: aip, nonSpeechObserve }, logsDir: logs, importDb: failImport });
  ok(!configured({ aReportFixed: true }).on(), 'aReportFixed alone leaves observation off');
  const enabled = configured({ on: true });
  ok(enabled.on(), 'config on:true enables observation');
  fs.writeFileSync(path.join(logs, MARK), '');
  ok(ns.on() && configured({ on: false }).on(), 'the on mark enables observation even with config on:false');
  fs.writeFileSync(path.join(logs, MARK_OFF), '');
  ok(!ns.on() && ns.status().mark_off === true, 'the off mark overrides the on mark');
  fs.rmSync(path.join(logs, MARK));
  ok(!enabled.on(), 'the off mark overrides config on:true');
  fs.rmSync(path.join(logs, MARK_OFF));
  fs.writeFileSync(path.join(logs, MARK), '');
  const ctx = makeCtx({ events: [ev(1, 'session_start', 0)], mem: s015Memory(REPAIR) });
  fs.writeFileSync(path.join(aip, 'memsql.off'), '');
  await ns.prepare();
  const L = ns.judge(input(s015Report(), ctx));
  ok(imports === 0 && L.db === null && L.backend.join() === 'files' && ns.status().memsql === false, 'with AIPlayers/memsql.off: no import of the SQLite module, backend files only');
  fs.rmSync(path.join(aip, 'memsql.off'));   // the default: the mod writes the database
  await ns.prepare(); await ns.prepare();
  const L2 = ns.judge(input(s015Report(), ctx));
  ok(imports === 1 && L2.backend.join() === 'files,sqlite' && L2.db?.ok === false && L2.db.why === 'no_module' && item(L2, 'a', 'a3').status === 'report_defect', `default (no memsql.off), module missing (this branch): one import try, db no_module, the files answer kept (${JSON.stringify(L2.db)})`);
  ns.write(L2, { loop: { calls: [{}], rounds: [] }, answer: { decision: 'hold', goal: null, plan: null }, error: null });
  ns.write(L2, { loop: { calls: [], rounds: [] }, answer: null, error: 'aborted' });
  const lines = fs.readFileSync(path.join(logs, LOG_FILE), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
  ok(lines.length === 2 && lines[0].sent === true && lines[0].outcome.decision === 'hold' && lines[1].sent === false && lines[1].outcome.error === 'aborted', 'write: one line per call, sent = a CLI call was made, outcome kept');
  // a reader that works (the memdb.mjs api of the sqlite-memory branch)
  const reader = { read: (fn) => ({ ok: true, boundary: { committed: 7, generation: 'g1' }, value: fn({
    currentChests: () => [{ x: -5, y: 3, contents_oid: 9 }], contents: () => [{ kind: 'CopperBar', amount: 3 }],
    events: ({ kind }) => (kind === 'order' ? [{ kind: 'order', session_id: 'A', committed_sequence: 2, event_id: 2, payload_json: JSON.stringify({ text: '기지 지켜', now: '미룸' }) }] : kind === 'session_start' ? [{ kind: 'session_start', session_id: 'A', committed_sequence: 1, event_id: 1 }] : []),
  }) }) };
  const ctxB = makeCtx({ events: [ev(1, 'session_start', 0)], mem: { chestId: [100], chestXY: [-5, 3], chestOpened: [NOW_UNIX - 10], chestItems: [0, 1630, 3] } });
  const rB = s015Report({ wake: { trigger: 'periodic' }, state: { body: { me: { hand: '', tile: '0,0' }, inventory_actions: { bag_slots: [] } }, work: { plan: { step: 1, of: 1, now: 'take CopperBar 3 chest:-5,3', next: [] } } } });
  const LB = observe(input(rB, ctxB), { sqlite: { reader } });
  const b1 = item(LB, 'b', 'b1', (x) => x.src === 'T2');
  ok(LB.db?.committed === 7 && LB.db.boundary_matched === 'unknown' && b1?.sqlite?.status === 'memory' && item(LB, 'b', 'b2').sqlite?.status === 'unsupported', `SQLite beside the files: b1 found there too, b2 unsupported (${JSON.stringify(b1?.sqlite)})`);
  ok(scene(LB, 'c').sqlite?.open_same === 1, `SQLite orders: one open in the current connection (${JSON.stringify(scene(LB, 'c').sqlite)})`);
  // Real WAL DB test: uses observations/entities directly (zero v_chest_current / v_chest_obs queries), closes readOnly per call,
  // and tracks incremental chest updates (contents -> absence -> new instance presence -> contents) and budgetMs protection.
  {
    const { DatabaseSync } = await import('node:sqlite');
    const real = await import('../memdb.mjs');
    const aip2 = path.join(T, 'aip-real'), dbDir = path.join(aip2, 'w'), file = path.join(dbDir, 'memory.sqlite');
    fs.mkdirSync(dbDir, { recursive: true });
    const wr = new DatabaseSync(file);
    wr.exec(`PRAGMA journal_mode = WAL;
      CREATE TABLE database_meta(id INTEGER PRIMARY KEY, world_id TEXT, generation_id TEXT, schema_version INTEGER, committed_sequence INTEGER, ready INTEGER, active_catalog TEXT);
      INSERT INTO database_meta VALUES(1, 'w', 'g1', 6, 3, 1, NULL);
      CREATE TABLE events(event_id INTEGER PRIMARY KEY, member_id TEXT, session_id TEXT, source TEXT, source_event_id INTEGER, kind TEXT, run_id TEXT, src TEXT, occurred_utc INTEGER, known_utc INTEGER, play REAL, committed_sequence INTEGER, payload_json TEXT);
      INSERT INTO events VALUES(1, 'gemini', 'A', 'exp', 1, 'session_start', NULL, NULL, 1, 1, 0, 1, '{}');
      INSERT INTO events VALUES(2, 'gemini', 'A', 'exp', 2, 'order', NULL, NULL, 2, 2, 1, 2, '{"text":"기지 지켜","now":"미룸"}');
      CREATE TABLE entities(entity_id INTEGER PRIMARY KEY, kind TEXT, source_id TEXT);
      INSERT INTO entities VALUES(1, 'object_kind', 'CopperBar');
      INSERT INTO entities VALUES(2, 'chest', 'c:inst1');
      INSERT INTO entities VALUES(3, 'chest', 'c:inst2');
      INSERT INTO entities VALUES(4, 'station', 's:bench');
      CREATE TABLE observations(observation_id INTEGER PRIMARY KEY, member_id TEXT, entity_id INTEGER, aspect TEXT, occupancy_key TEXT, x INTEGER, y INTEGER, observed_utc INTEGER, complete INTEGER, via TEXT, committed_sequence INTEGER);
      INSERT INTO observations VALUES(8, 'gemini', 4, 'presence', 'tile:-5,3', -5, 3, 4, 1, 'in_view', 2);
      INSERT INTO observations VALUES(9, 'gemini', 2, 'contents', 'tile:-5,3', -5, 3, 5, 1, 'opened', 3);
      CREATE TABLE observation_items(observation_id INTEGER, slot INTEGER, kind_entity INTEGER, amount INTEGER);
      INSERT INTO observation_items VALUES(9, 0, 1, 3);`);
    let opens = 0, closes = 0;
    const seenSql = [];
    const origPrepare = DatabaseSync.prototype.prepare;
    DatabaseSync.prototype.prepare = function (sql, ...rest) {
      seenSql.push(String(sql));
      return origPrepare.call(this, sql, ...rest);
    };
    try {
      class Counted extends real.MemDbReader { open() { const had = !!this.db, r = super.open(); if (!had && this.db) opens++; return r; } close() { if (this.db) closes++; super.close(); } }
      const nsR = createNsObserve({ cfg: { aiPlayers: aip2 }, logsDir: logs, importDb: async () => ({ ...real, MemDbReader: Counted }) });
      await nsR.prepare();
      const LR = nsR.judge(input(rB, ctxB)), LR2 = nsR.judge(input(rB, ctxB));
      const b1r = item(LR, 'b', 'b1', (x) => x.src === 'T2');
      ok(LR.db?.ok === true && LR.db.committed === 3 && b1r?.sqlite?.status === 'memory' && b1r.sqlite.chests?.[0]?.n === 3 && scene(LR, 'c').sqlite?.open_same === 1 && LR2.db?.ok === true,
        `real reader: b1 and the orders read from the database (${JSON.stringify(LR.db)} ${JSON.stringify(b1r?.sqlite)} ${JSON.stringify(scene(LR, 'c').sqlite)})`);
      ok(opens === 2 && closes === 2, `real reader: opened readOnly for each judgment and closed before it returned (opens ${opens}, closes ${closes})`);
      // Incremental chest updates: absence -> new instance presence (unknown contents) -> new instance contents
      wr.exec(`INSERT INTO observations VALUES(10, 'gemini', NULL, 'absence', 'tile:-5,3', -5, 3, 6, 1, 'in_view', 4);
        UPDATE database_meta SET committed_sequence = 4 WHERE id = 1;`);
      const LAbs = nsR.judge(input(rB, ctxB));
      ok(item(LAbs, 'b', 'b1', (x) => x.src === 'T2')?.sqlite?.status === 'none', `incremental absence clears chest (${JSON.stringify(item(LAbs, 'b', 'b1', (x) => x.src === 'T2')?.sqlite)})`);
      wr.exec(`INSERT INTO observations VALUES(11, 'gemini', 2, 'presence', 'tile:-5,3', -5, 3, 7, 1, 'in_view', 5);
        UPDATE database_meta SET committed_sequence = 5 WHERE id = 1;`);
      const LSamePres = nsR.judge(input(rB, ctxB));
      ok(item(LSamePres, 'b', 'b1', (x) => x.src === 'T2')?.sqlite?.status === 'none', `same instance presence after absence invalidates pre-absence contents (${JSON.stringify(item(LSamePres, 'b', 'b1', (x) => x.src === 'T2')?.sqlite)})`);
      wr.exec(`INSERT INTO observations VALUES(12, 'gemini', 3, 'presence', 'tile:-5,3', -5, 3, 8, 1, 'in_view', 6);
        UPDATE database_meta SET committed_sequence = 6 WHERE id = 1;`);
      const LPres = nsR.judge(input(rB, ctxB));
      ok(item(LPres, 'b', 'b1', (x) => x.src === 'T2')?.sqlite?.status === 'none', `incremental new instance presence does not inherit old contents (${JSON.stringify(item(LPres, 'b', 'b1', (x) => x.src === 'T2')?.sqlite)})`);
      wr.exec(`INSERT INTO observations VALUES(13, 'gemini', 3, 'contents', 'tile:-5,3', -5, 3, 9, 1, 'opened', 7);
        INSERT INTO observation_items VALUES(13, 0, 1, 7);
        UPDATE database_meta SET committed_sequence = 7 WHERE id = 1;`);
      const LNew = nsR.judge(input(rB, ctxB));
      const b1New = item(LNew, 'b', 'b1', (x) => x.src === 'T2');
      ok(b1New?.sqlite?.status === 'memory' && b1New.sqlite.chests?.[0]?.n === 7, `incremental new instance contents updates stock to 7 (${JSON.stringify(b1New?.sqlite)})`);
      const viewQueries = seenSql.filter((s) => /\bv_chest_current\b|\bv_chest_obs\b/i.test(s));
      ok(viewQueries.length === 0, `real reader executes 0 v_chest_current/v_chest_obs queries (${viewQueries.length})`);
      // Budget exceeded before sqliteSide: DB is not opened and returns why:'budget'
      let preOpens = 0, preClock = 0;
      const preReader = new real.MemDbReader(file, { expect: { world: 'w' } });
      const origOpen = preReader.open.bind(preReader);
      preReader.open = () => { preOpens++; return origOpen(); };
      const LPreBud = observe(input(rB, ctxB), { budgetMs: 50, clock: () => (preClock += 100), sqlite: { reader: preReader } });
      ok(preOpens === 0 && LPreBud.db?.ok === false && LPreBud.db?.why === 'budget' && item(LPreBud, 'b', 'b1', (x) => x.src === 'T2')?.sqlite?.why === 'budget',
        `budget exceeded before sqliteSide skips DB open (${JSON.stringify(LPreBud.db)}, opens ${preOpens})`);
      // Budget exceeded mid-pagination in chestObservations: returns lookup_error/budget (not 'none'), preserves obsAfter for next call
      const pageCalls = [];
      let pageNow = 0;
      const pagedReader = {
        read: (fn) => ({
          ok: true,
          boundary: { committed: 10, generation: 'g-paged' },
          value: fn({
            chestObservations: ({ after }) => {
              pageCalls.push(after);
              if (after === 0) {
                pageNow = 100; // exceed 50 ms budget before second page
                return Array.from({ length: 2000 }, (_, i) => ({
                  observation_id: i + 1, entity_id: 2, aspect: 'presence', occupancy_key: 'tile:-5,3', x: -5, y: 3,
                }));
              }
              return [{ observation_id: 2001, entity_id: 2, aspect: 'contents', occupancy_key: 'tile:-5,3', x: -5, y: 3 }];
            },
            maxObservationId: () => 2001,
            contents: () => [{ kind: 'CopperBar', amount: 5 }],
            events: () => [],
          }, { committed: 10, generation: 'g-paged' }),
        }),
      };
      const LMid1 = observe(input(rB, ctxB), { budgetMs: 50, clock: () => pageNow, sqlite: { reader: pagedReader } });
      const b1Mid1 = item(LMid1, 'b', 'b1', (x) => x.src === 'T2');
      ok(LMid1.db?.ok === true && b1Mid1?.sqlite?.status === 'lookup_error' && b1Mid1?.sqlite?.why === 'budget' && pageCalls.length === 1 && pageCalls[0] === 0,
        `mid-pagination budget returns lookup_error/budget without false 'none' (${JSON.stringify(b1Mid1?.sqlite)}, calls ${JSON.stringify(pageCalls)})`);
      pageNow = 0;
      const LMid2 = observe(input(rB, ctxB), { budgetMs: 50, clock: () => pageNow, sqlite: { reader: pagedReader } });
      const b1Mid2 = item(LMid2, 'b', 'b1', (x) => x.src === 'T2');
      ok(b1Mid2?.sqlite?.status === 'memory' && b1Mid2.sqlite.chests?.[0]?.n === 5 && pageCalls.length === 2 && pageCalls[1] === 2000,
        `next call resumes from preserved obsAfter=2000 (${JSON.stringify(b1Mid2?.sqlite)}, calls ${JSON.stringify(pageCalls)})`);
    } finally {
      DatabaseSync.prototype.prepare = origPrepare;
    }
    wr.close();
    const left = ['-wal', '-shm'].filter((x) => fs.existsSync(file + x));
    ok(!left.length, `real reader: no connection held — the writer closing last leaves no ${left.join(' / ') || '-wal / -shm'} (the live R4a)`);
  }
}

// TCD1 1-8③: me.gear names the mining-tool role '캐는 도구' (a drill or a sledge is one); its items are tools by the role, not by the name
{
  const above = (word) => gearRoles(`근접 무기 1개 중 쓸 수 있는 것 1개: CopperSword[슬롯 4, 손] ${word}(내구도 500/최대 250) · 무기 피해 23`).get(4)?.good;
  ok(above('강화됨') === true && above('보강됨') === true, 'gearRoles: a reinforced weapon is good, by the word of now and of the older logs');
  const roles = gearRoles('캐는 도구 2개 중 쓸 수 있는 것 1개: DrillTool[슬롯 2] 새것(내구도 250/250) · 캐기 피해 105(추정), IronSledge[슬롯 4, 손] 닳음(내구도 12/300, 4%) — 곧 부서짐 · 캐기 피해 90(추정) / 캐는 무기 1개 중 쓸 수 있는 것 1개 — 무기이면서 벽을 캠: CopperMiningBeam[슬롯 7] 쓸 만함(내구도 50/100, 50%) · 캐기 피해 40(추정) · 무기 피해 20 / 근접 무기 1개 중 쓸 수 있는 것 1개: WoodSword[슬롯 3] 새것(내구도 88/88)');
  ok(roles.get(2)?.role === 'tool' && roles.get(4)?.role === 'tool' && roles.get(4)?.held === true && roles.get(7)?.role === 'weapon' && roles.get(3)?.role === 'weapon',
    `gearRoles: '캐는 도구' items (a drill, a sledge) are tools, '캐는 무기' and '근접 무기' weapons (${JSON.stringify([...roles])})`);
  const c = cueA({ wake: { trigger: 'gear_worn' }, state: { body: { me: { hand: 'IronSledge', gear: '캐는 도구 1개 중 쓸 수 있는 것 1개 — 모두 닳아 곧 부서짐: IronSledge[슬롯 4, 손] 닳음(내구도 12/300, 4%) — 곧 부서짐 · 캐기 피해 90(추정)' }, inventory_actions: { bag_slots: [{ slot: 4, item: 'IronSledge', variation: 0, state: '닳음(내구도 12/300, 4%)', count: 1 }] } } } });
  ok(c?.worn_kind === 'tool' && c.slots[0].kind === 'tool', `a worn sledge counts as a tool by its me.gear role (the name alone would say weapon) (${JSON.stringify(c)})`);
}

// TCD1-2: an older log ('곡괭이 n자루') and a part whose items all broke ('쓸 수 있는 … 없음') keep the role; a mining weapon stays a weapon
{
  const sledge = (gear) => cueA({ wake: { trigger: 'gear_broken' }, state: { body: { me: { hand: 'IronSledge', gear }, inventory_actions: { bag_slots: [{ slot: 4, item: 'IronSledge', variation: 0, state: '부서짐(내구도 0/최대 300)', count: 1 }, { slot: 5, item: 'WoodMiningPick', variation: 0, state: '쓸 만함(내구도 82/200, 41%)', count: 1 }] } } } });
  const old = sledge('곡괭이 2자루 중 쓸 수 있는 것 1자루: IronSledge[슬롯 4, 손] 부서짐(내구도 0/최대 300) — 들고 쳐도 도구 효과 없음(캐기는 맨손 수준) · 캐기 피해 90(추정), WoodMiningPick[슬롯 5] 쓸 만함(내구도 82/200, 41%) · 캐기 피해 37(추정)');
  ok(old?.worn_kind === 'tool' && old.slots[0].kind === 'tool' && old.spare_ok === true, `an older log '곡괭이 2자루 …': the broken sledge is a tool and the wood pick its spare (${JSON.stringify(old)})`);
  const none = sledge('쓸 수 있는 캐는 도구 없음 — 가진 1개가 부서짐; 캐기는 맨손 수준: IronSledge[슬롯 4, 손] 부서짐(내구도 0/최대 300) · 캐기 피해 90(추정)');
  ok(none?.worn_kind === 'tool' && none.slots[0].kind === 'tool', `'쓸 수 있는 캐는 도구 없음 …': the broken sledge is still a tool (${JSON.stringify(none)})`);
  const noneOld = sledge('쓸 수 있는 곡괭이 없음 — 1자루가 부서짐; 캐기는 맨손 수준: IronSledge[슬롯 4, 손] 부서짐(내구도 0/최대 300)');
  ok(noneOld?.worn_kind === 'tool', `an older '쓸 수 있는 곡괭이 없음 …' too (${JSON.stringify(noneOld)})`);
  const beam = cueA({ wake: { trigger: 'gear_worn' }, state: { body: { me: { hand: 'LaserDrillTool', gear: '캐는 도구 1개 중 쓸 수 있는 것 1개: WoodMiningPick[슬롯 5] 쓸 만함(내구도 82/200, 41%) · 캐기 피해 37(추정) / 캐는 무기 1개 중 쓸 수 있는 것 1개 — 모두 닳아 곧 부서짐 — 무기이면서 벽을 캠(…): LaserDrillTool[슬롯 6, 손] 닳음(내구도 5/100, 5%) — 곧 부서짐 · 캐기 피해 40(추정) · 무기 피해 20' }, inventory_actions: { bag_slots: [{ slot: 5, item: 'WoodMiningPick', variation: 0, state: '쓸 만함(내구도 82/200, 41%)', count: 1 }, { slot: 6, item: 'LaserDrillTool', variation: 0, state: '닳음(내구도 5/100, 5%)', count: 1 }] } } } });
  ok(beam?.worn_kind === 'weapon' && beam.spare_ok === false, `a worn mining weapon (LaserDrillTool, 'Drill' in its name) stays a weapon with no weapon spare (${JSON.stringify(beam)})`);
}

// cueA alone: broken armor worn (with empty gear slot tail intact)
{
  const c = cueA({ wake: { trigger: 'gear_broken' }, state: { body: { inventory_actions: { bag_slots: [], equipment: '착용: head[51]=WoodHelm(변형 0, 부서짐(내구도 0/최대 45) — 장비 효과 없음, 개수 1) · 빈 칸: chest, legs, ring1, lantern, pouch1, pet. 가방 조작 가능' }, me: {} } } });
  ok(c?.worn_kind === 'armor' && c.slots.length === 1 && c.slots[0].pct === 0 && c.slots[0].broken === true && c.trigger_gear === true && c.held === false, `broken armor worn with empty gear slots: armor, 0%, trigger_gear (${JSON.stringify(c)})`);
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
