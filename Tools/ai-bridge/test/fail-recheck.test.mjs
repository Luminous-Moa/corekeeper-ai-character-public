// fail-recheck.test.mjs — fail-recheck.mjs (the past failures of a chosen plan) and the act records it reads (memstore.mjs actOf /
// runActsOf, memrender.mjs actText): the case of 2026-11-28 (HeartBerrySeed on the Crystal plots, the host's words, the rect where it was
// done) in the shape the e9a1463b code writes (fixtures/fail-recheck: the session's real events + one range failure act + the acts of
// the run that did it), then each rule on made-up records: the same work, the place, stale (a)(b)(c), the chain's conditions, already in
// the prompt, the words, and one decision's run with a fake member CLI (asked, kept, no time -> the next turn, a bad second answer, the
// mod gone, off, members).
// Run: node test/fail-recheck.test.mjs   (temp folders only)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { MemIndex, FileStore, readFarmPlots, actOf } from '../memstore.mjs';
import { actText } from '../memrender.mjs';
import { DbIndex } from '../memstore-db.mjs';
import { assemble } from '../assemble.mjs';
import { createSelector, readSideBundle } from '../select.mjs';
import { createFront } from '../front.mjs';
import { runQueries, contextOf } from '../memory.mjs';
import { goalFacts, eventsFacts } from './report-fixture.mjs';
import { briefRawOf } from './assemble-drive.mjs';
import { answerSteps, planSteps, sameWork, inWhere, readRecords, records, staleOf, hostChain, failGroups, plotSet, collectShown, isGroupShown, renderFacts, factsText, reaskText, REASK_END, keptPlace, createFailRecheck, readWayMemory, isPersistentFail, resultHostChain, when, OFF_FILE, LOG_FILE } from '../fail-recheck.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${String(extra).slice(0, 1200)}` : ''}`); } else console.log(`  [OK] ${what}`); };
const TMP = fs.mkdtempSync(path.join(os.tmpdir(), 'fail-recheck-'));

const CASE = path.join(HERE, 'fixtures', 'fail-recheck', 'w0a', 'claude');
const caseStore = () => { const idx = new MemIndex(CASE, null); idx.refresh(); return new FileStore(idx, {}); };
const CASE_PLOTS = plotSet(readFarmPlots(CASE));
const step = (mode, item, where) => answerSteps({ decision: 'set', goal: { do: 'farm', mode, item, where, count: 20 } });

// a store of made-up events (ids in order), the member folder in TMP
let nDir = 0;
function storeOf(events, plots = null) {
  const dir = path.join(TMP, `w${++nDir}`, 'claude');
  fs.mkdirSync(dir, { recursive: true });
  if (plots) fs.writeFileSync(path.join(dir, '..', 'farm-plots.json'), JSON.stringify({ v: 1, plots: plots.map(([x, y]) => [x, y, 1]) }));
  fs.writeFileSync(path.join(dir, 'events.jsonl'), events.map((e, i) => JSON.stringify({ id: i + 1, sess: 's1', t: 1_800_000_000 + i, play: i, ents: [], src: 'game', run: null, ...e })).join('\n') + '\n');
  const idx = new MemIndex(dir, null); idx.refresh();
  return new FileStore(idx, {});
}
const fieldTiles = [[0, 0], [1, 0], [2, 0], [5, 5], [6, 5], [10, 10]];
const FIELD = plotSet(fieldTiles.map(([x, y]) => ({ x, y })));
const gs = (run, key, extra = {}) => ({ kind: 'goal_start', run, d: { key, count: 5, start: 0, source: 'llm:claude#1', ...extra } });
const ge = (run, key, outcome, extra = {}) => ({ kind: 'goal_end', run, d: { run, sess: 's1', key, kind: 'farm', item: key.split(':')[1] || '', outcome, ...extra } });
const rangeFail = (run, where, tiles, extra = {}) => ({ kind: 'act', run, d: { v: 1, act: 'farm.plant', key: 'farm:SeedA', item: 'SeedA', step_item: 'SeedA', res: 'fail', target: { type: 'area', name: '범위', where }, tile: tiles[0]?.slice(0, 2),
  state: { cut: { Crystal: tiles.length }, cut_tiles: tiles, seed_grounds: ['Dirt'] }, why: '범위 안 심을 빈 칸 0(빈 칸 3)', why_code: '0', ...extra } });
const chat = (text, sess = 's1') => ({ kind: 'chat', sess, src: 'host', d: { from: 'Lu', role: 'host', to: ['Claude'], text } });
const order = (text, now, report, sess = 's1') => ({ kind: 'order', sess, src: 'llm', d: { text, was: '받음', now, report } });
const planRes = (report, goal, extra = {}, sess = 's1') => ({ kind: 'plan_result', sess, src: 'llm', d: { result: 'accepted', report, decision: 'set', goal, ...extra } });

console.log('1. (a) the recorded case: HeartBerrySeed on the Crystal plots, the host words, done at the rect');
{
  const store = caseStore();
  ok(CASE_PLOTS && CASE_PLOTS.size === 396 && CASE_PLOTS.has('-6,-10') && CASE_PLOTS.has('-5,-10'), 'the world\'s ledger: 396 plots, the Crystal tiles among them');
  const rec = records(store);
  const s102 = rec.segs.find((s) => s.run === 'e189d933.102'), s126 = rec.segs.find((s) => s.run === 'e189d933.126');
  ok(s102?.where === 'farm' && s102.mode === 'plant' && s102.how === 'plan' && !s102.completed, 'an old goal_start\'s where: llm:claude#9 -> report 9\'s second step "farm HeartBerrySeed 20 farm mode=plant" (not its first, harvest)', JSON.stringify(s102));
  ok(s126?.where === 'rect:-18,-5,-12,1' && s126.mode === 'plant' && s126.completed, '.126: llm:claude#14 -> report 14 (its plan_result written just after the goal_start), completed', JSON.stringify(s126));
  ok(rec.open === 'e189d933.130', 'the run open at the end of the records is left out (its report says it)');
  const farm = failGroups(store, step('plant', 'HeartBerrySeed', 'farm'), { plots: CASE_PLOTS });
  ok(farm.length === 1 && farm[0].tiles.length === 6 && farm[0].fails.length === 1 && farm[0].fails[0].row.run === 'e189d933.102', 'where farm: the .102 range failure is related (its left-out tiles are ledger plots) and not stale', JSON.stringify(farm.map((g) => g.key)));
  const c = farm[0]?.chain;
  ok(c?.fixed && c.fixed.chat.id === 113 && c.fixed.order.report === 13 && c.fixed.plan.id === 121 && c.fixed.seg.run === 'e189d933.126',
    'D5518 (e113) is the words that led to success: 따름 report 13 -> accepted set answer e121 plans the same work at rect:-18,-5,-12,1 (no failed tile in it) -> .126 completed there (started from report 14)');
  ok(c && c.open.length === 0, 'D4774 (e103) is not attached: 따름 but its answer (report 11) was hold — no same work planned (HEAD 결정: the same-work condition); D5295 (e112) only 답함');
  ok(failGroups(store, step('plant', 'HeartBerrySeed', 'rect:-18,-5,-12,1'), { plots: CASE_PLOTS }).length === 0, 'where rect:-18,-5,-12,1: none of the left-out tiles is in it — not asked');
  ok(failGroups(store, answerSteps({ decision: 'set', plan: [{ do: 'farm', mode: 'hoe', where: 'rect:-18,-5,-12,1', count: 18 }] }), { plots: CASE_PLOTS }).length === 0, '(b) .123 (hoe, nothing new to till) wrote no act: the hoe step has nothing to ask');
  const text = factsText(farm, { store, nowSec: 1795868209 + 3 * 86400, hostName: '1' });
  const want = [
    /^지난 실패 사실 — 앞선 답의 단계 "farm plant HeartBerrySeed \(where farm\)"과 같은 일에서 전에 안 된 기록이 있다\. 모드가 기록한 사실과 호스트가 한 말이고, 이번 보고에는 없던 것이다:$/,
    /^- \d{1,2}\/\d{1,2} \d\d:\d\d 씨앗 심기 HeartBerrySeed\(farm\): 범위 공용 밭에서 막힘 — 모드가 본 까닭 "범위 안 심을 빈 칸 0\(빈 칸 6, 씨앗 가방 20, 빈 칸 6칸은 Crystal — HeartBerrySeed는 Dirt·Grass에서만 자람\)"\. 땅이 맞지 않아 뺀 칸: \(-6,-10\) \(-5,-10\) \(-7,-10\) 외 3칸, 모두 Crystal\. HeartBerrySeed이\(가\) 자라는 땅: Dirt·Grass$/,
    /^- 그 뒤 호스트\(1\)가 너에게 한 말과 네가 적은 지시 상태:$/,
    /^ {2}· 바로잡아 성공으로 이어진 말: \d{1,2}\/\d{1,2} \d\d:\d\d "@Claude 크리스탈 블록에서는 못 심어\. 네가 원기베리 캤던 곳에 심어봐\." — 따름\(보고 13\)\. 그 답의 계획 "farm HeartBerrySeed 18 rect:-18,-5,-12,1 mode=plant" → 완료: rect:-18,-5,-12,1에서 18칸 심음\(땅 Dirt 18칸\)\.$/,
  ];
  const lines = text.split('\n');
  ok(lines.length === want.length && want.every((re, i) => re.test(lines[i])) && !text.includes('[r:') && !text.includes('목표 farm:'), 'the facts block, line by line (clockRel, human mode name, 막힘, no internal keys)', text);
  const answer = { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm', count: 20 }, say: '원기베리 심을게!' };
  const re = reaskText(answer, text);
  ok(re.startsWith(`\n너의 앞선 답: ${JSON.stringify(answer)}\n지난 실패 사실`) && re.endsWith(REASK_END) && REASK_END.includes('say·order·standing·direction·project'), 'the re-ask: the first answer, the facts, then "write the whole answer again" with the lasting fields');
  const rendered = renderFacts(farm, { store, nowSec: 1795868209 + 3 * 86400, hostName: '1', world: 'w0a', member: 'claude' });
  ok(rendered.text === text && isGroupShown(collectShown({ world: 'w0a', member: 'claude', carriedRefs: rendered.refs }), farm[0], { world: 'w0a', member: 'claude' }),
    'renderFacts emits structured exposure refs for the carried block (next decision does not re-ask)');
}

console.log('2. steps and the same work (i)');
{
  const p = planSteps('goto tile:-15,-2 → farm rect:-18,-5,-12,1 mode=hoe count=18 → farm HeartBerrySeed 18 rect:-18,-5,-12,1 mode=plant → farm farm mode=harvest count=20 → farm SeedA#v0 max_count=3(명시 상한)');
  ok(p.length === 5 && p[1].where === 'rect:-18,-5,-12,1' && p[1].mode === 'hoe' && p[1].item === '' && p[2].item === 'HeartBerrySeed' && p[2].count === 18 && p[2].mode === 'plant' && p[3].where === 'farm' && p[3].mode === 'harvest'
    && p[4].item === 'SeedA' && p[4].where === '', 'planSteps: do, item (no #v), count, where (first plain word before key=value words), mode', JSON.stringify(p));
  const a = answerSteps({ decision: 'set', plan: [{ do: 'farm' }, { do: 'farm', mode: 'plant' }, { do: 'farm', mode: 'plant', item: 'SeedA#v1', where: 'tiles' }] });
  ok(a.length === 3 && a[0].mode === '' && a[2].item === 'SeedA' && a[2].where === 'tiles', 'answerSteps: the plan\'s goals (a mode-less farm kept, the run asks only for steps with a mode)');
  const named = { act: 'farm.plant', item: 'HeartBerrySeed', stepItem: 'HeartBerrySeed' }, unnamed = { act: 'farm.plant', item: 'SeedB', stepItem: '' };
  ok(sameWork({ mode: 'plant', item: 'HeartBerrySeed' }, named) && !sameWork({ mode: 'plant', item: '' }, named) && sameWork({ mode: 'plant', item: '' }, unnamed) && !sameWork({ mode: 'plant', item: 'HeartBerrySeed' }, unnamed) && !sameWork({ mode: 'water', item: 'HeartBerrySeed' }, named) && !sameWork({ mode: '', item: 'HeartBerrySeed' }, named),
    '(i) a step with no item meets only failures of no item; an item step only that item\'s; another mode none; no mode none');
  ok(inWhere(0, 0, 'farm', FIELD) && !inWhere(3, 3, 'farm', FIELD) && inWhere(3, 3, 'rect:5,5,0,0', null) && inWhere(5, 5, 'tile:5,5', null) && inWhere(-1, 2, 'region:3,4;-1,2', null) && !inWhere(-1, 2, 'region:3,4;-11,2', null) && inWhere(1, 0, '', FIELD) && inWhere(1, 0, 'tiles', FIELD) && !inWhere(0, 0, 'pot:CookingPot@0,0', FIELD),
    'inWhere: farm / tiles / none = the ledger, rect either corner order, tile, region by whole entries');
}

console.log('3. the place, stale (c), the cap');
{
  const crystal = [[0, 0, 'Crystal'], [1, 0, 'Crystal']];
  const evs = [gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }), rangeFail('s1.1', 'farm', crystal), ge('s1.1', 'farm:SeedA', 'replaced', { mode: 'plant', where: 'farm' }), gs('s1.4', 'gather:Wood')];
  const st = storeOf(evs);
  ok(failGroups(st, step('plant', 'SeedA', 'farm'), { plots: FIELD }).length === 1 && failGroups(st, step('plant', 'SeedA', 'rect:5,5,6,6'), { plots: FIELD }).length === 0, 'related by a failed tile in the step\'s where, not by the where words');
  ok(failGroups(st, step('plant', 'SeedA', 'farm'), { plots: null }).length === 1, 'no ledger: a farm step meets a farm failure by its where words');
  // (c) the same work at the same where completed with no failure inside
  const c = storeOf([...evs, gs('s1.5', 'farm:SeedA', { mode: 'plant', where: 'farm' }), ge('s1.5', 'farm:SeedA', 'completed', { mode: 'plant', where: 'farm' }), gs('s1.7', 'gather:Wood')]);
  ok(failGroups(c, step('plant', 'SeedA', 'farm'), { plots: FIELD }).length === 0, '(c) the same work done at farm with no failure since: the range failure is stale');
  const c2 = storeOf([...evs, gs('s1.5', 'farm:SeedA', { mode: 'plant', where: 'farm' }), rangeFail('s1.5', 'farm', [[2, 0, 'Crystal']]), ge('s1.5', 'farm:SeedA', 'completed', { mode: 'plant', where: 'farm' }), gs('s1.8', 'gather:Wood')]);
  const g2 = failGroups(c2, step('plant', 'SeedA', 'farm'), { plots: FIELD });
  ok(g2.length === 1 && g2[0].fails.length === 2 && g2[0].tiles.length === 3, '(c) …but a completed run with a failure of the same work inside is no "done without failure": both failures stay', JSON.stringify(g2.map((g) => g.tiles)));
  // the goal_continue where (d): a run set again elsewhere — two segments, the end belongs to the last
  const d = storeOf([gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }), { kind: 'goal_continue', run: 's1.1', d: { key: 'farm:SeedA', count: 5, source: 'llm:claude#2', mode: 'plant', where: 'rect:5,5,6,6' } }, ge('s1.1', 'farm:SeedA', 'completed', { mode: 'plant', where: 'rect:5,5,6,6' })]);
  const segs = readRecords(d).segs;
  ok(segs.length === 2 && segs[0].where === 'farm' && !segs[0].completed && segs[1].where === 'rect:5,5,6,6' && segs[1].completed && segs[1].how === 'line', '(d) goal_continue\'s where starts a new segment; only the last where ends completed');
  // the cut cap (검수-2 사소-5): every recorded tile done since, cut_more > 0 — kept as "partly unknown"
  const cap = storeOf([gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }), rangeFail('s1.1', 'farm', crystal, { state: { cut: { Crystal: 25 }, cut_tiles: crystal, cut_more: 23 } }), ge('s1.1', 'farm:SeedA', 'replaced'),
    gs('s1.4', 'farm:SeedA', { mode: 'plant', where: 'rect:0,0,1,0' }), ge('s1.4', 'farm:SeedA', 'replaced', { mode: 'plant', where: 'rect:0,0,1,0', acts: [{ act: 'farm.plant', item: 'SeedA', where: 'rect:0,0,1,0', ok: 2, fail: 0, tiles: [[0, 0], [1, 0]] }] }), gs('s1.6', 'gather:Wood')]);
  const gc = failGroups(cap, step('plant', 'SeedA', 'farm'), { plots: FIELD });
  ok(gc.length === 1 && gc[0].tiles.length === 0 && gc[0].fails[0].unknownMore === 23, 'the cut cap: the 20 recorded tiles all done since, 23 more not recorded — the group stays (partly unknown)', JSON.stringify(gc.map((g) => g.fails.map((x) => x.unknownMore))));
  const capText = factsText(gc, { store: cap, nowSec: 1_800_000_100 });
  ok(capText.includes('땅이 맞지 않아 뺀 칸 23칸(좌표 기록 없음, 지금도 그런지 모름)'), 'its words say the rest is not known', capText);
  const capNo = storeOf([gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }), rangeFail('s1.1', 'farm', crystal), ge('s1.1', 'farm:SeedA', 'replaced'),
    gs('s1.4', 'farm:SeedA', { mode: 'plant', where: 'rect:0,0,1,0' }), ge('s1.4', 'farm:SeedA', 'replaced', { acts: [{ act: 'farm.plant', item: 'SeedA', where: 'rect:0,0,1,0', ok: 2, fail: 0, tiles: [[0, 0], [1, 0]] }] }), gs('s1.6', 'gather:Wood')]);
  ok(failGroups(capNo, step('plant', 'SeedA', 'farm'), { plots: FIELD }).length === 0, '(c-a) every tile done since and nothing more: stale');
}

console.log('4. stale (a)(b): a tile done since, a ground changed since');
{
  const crystal = [[0, 0, 'Crystal'], [1, 0, 'Crystal'], [2, 0, 'Crystal']];
  const base = [gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }), rangeFail('s1.1', 'farm', crystal), ge('s1.1', 'farm:SeedA', 'replaced')];
  // (a) a later run planted (0,0)
  const a = storeOf([...base, gs('s1.4', 'farm:SeedA', { mode: 'plant', where: 'tile:0,0' }), ge('s1.4', 'farm:SeedA', 'completed', { mode: 'plant', where: 'tile:0,0', acts: [{ act: 'farm.plant', item: 'SeedA', where: 'tile:0,0', ok: 1, fail: 0, tiles: [[0, 0]] }] }), gs('s1.6', 'gather:Wood')]);
  const ga = failGroups(a, step('plant', 'SeedA', 'farm'), { plots: FIELD });
  ok(ga.length === 1 && ga[0].tiles.length === 2 && !ga[0].tiles.some((t) => t[0] === 0), '(a) the tile planted since leaves the group; the others stay');
  // (b) the ground fix turned (1,0) to Dirt: an ok act with no run open (검수-2 사소-3), and (2,0) by a later run's groundfix sum
  const b = storeOf([...base, { kind: 'act', run: null, d: { v: 1, act: 'farm.groundfix', res: 'ok', target: { type: 'tile', name: '밭 바닥', where: '' }, tile: [1, 0], state: { tileset: 'Dirt', was: 'Crystal' }, why: 'Crystal→Dirt', why_code: 'groundfix' } },
    gs('s1.5', 'gather:Wood'), ge('s1.5', 'gather:Wood', 'completed', { acts: [{ act: 'farm.groundfix', item: '', where: '', ok: 1, fail: 0, tiles: [[2, 0, 'Dirt']] }] }), gs('s1.7', 'gather:Stone')]);
  const gb = failGroups(b, step('plant', 'SeedA', 'farm'), { plots: FIELD });
  ok(gb.length === 1 && gb[0].tiles.length === 1 && gb[0].tiles[0][0] === 0 && gb[0].fails[0].changed.length === 2, '(b) the tiles whose ground changed since leave the group (a ground fix act with no goal, a run\'s groundfix sum)', JSON.stringify(gb.map((g) => [g.tiles, g.fails[0].changed])));
  const tb = factsText(gb, { store: b, nowSec: 1_800_000_100 });
  ok(tb.includes('지금 달라짐: (1,0) 땅 Dirt로 바뀜, (2,0) 땅 Dirt로 바뀜') && tb.includes('땅이 맞지 않아 뺀 칸: (0,0), 모두 Crystal'), 'a group partly stale: the tiles left, and "지금 달라짐" for the changed ones', tb);
  const all = storeOf([...base, ...[0, 1, 2].map((x) => ({ kind: 'act', run: null, d: { v: 1, act: 'farm.groundfix', res: 'ok', target: { type: 'tile' }, tile: [x, 0], state: { tileset: 'Dirt', was: 'Crystal' } } })), gs('s1.7', 'gather:Wood')]);
  ok(failGroups(all, step('plant', 'SeedA', 'farm'), { plots: FIELD }).length === 0, '(b) every failed tile turned to the seed\'s ground: the failure is stale (L11)');
  // a transient tile failure (no_change) is skipped by default persistentOnly=true, included when persistentOnly=false or backed by active way-memory.json
  const tf = storeOf([gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }), { kind: 'act', run: 's1.1', d: { v: 1, act: 'farm.plant', key: 'farm:SeedA', item: 'SeedA', step_item: 'SeedA', res: 'fail', target: { type: 'tile', name: '심을 칸', where: 'farm' }, tile: [5, 5], state: { tileset: 'Crystal', dug: true, wet: false }, why: '눌러도 칸 상태가 바뀌지 않음', why_code: 'no_change' } }, ge('s1.1', 'farm:SeedA', 'replaced'), gs('s1.4', 'gather:Wood')]);
  const gtPersist = failGroups(tf, step('plant', 'SeedA', 'farm'), { plots: FIELD });
  const gtAll = failGroups(tf, step('plant', 'SeedA', 'farm'), { plots: FIELD, persistentOnly: false });
  const gtBacked = failGroups(tf, step('plant', 'SeedA', 'farm'), { plots: FIELD, wayMem: [{ id: 1, reason: 23, sub: '', tiles: [[5, 5, '']], firstUnix: 1, lastUnix: 2, count: 1, blocks: '옆에 설 칸 없음', words: '', released: false, releasedUnix: 0, releasedBy: '' }] });
  ok(gtPersist.length === 0 && gtAll.length === 1 && gtBacked.length === 1 && gtAll[0].tiles[0][2] === 'Crystal'
    && factsText(gtAll, { store: tf, nowSec: 1_800_000_100 }).includes('칸 (5,5)에서 막힘 — 모드가 본 까닭 "눌러도 칸 상태가 바뀌지 않음"(땅 Crystal)'),
    'transient tile failure (no_change): skipped under persistentOnly=true, included under persistentOnly=false or active NoStand');
}

console.log('5. the chain\'s conditions (f)(g), the same words twice, unresolved, done elsewhere');
{
  const crystal = [[0, 0, 'Crystal']];
  const head = [gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }), rangeFail('s1.1', 'farm', crystal), ge('s1.1', 'farm:SeedA', 'replaced')];
  const done = [gs('s1.20', 'farm:SeedA', { mode: 'plant', where: 'rect:5,5,6,6' }), ge('s1.20', 'farm:SeedA', 'completed', { mode: 'plant', where: 'rect:5,5,6,6' })];
  const W = '@Claude 거기 말고 저기 심어';
  const chainOf = (evs) => { const st = storeOf(evs); const g = failGroups(st, step('plant', 'SeedA', 'farm'), { plots: FIELD }); return g[0]?.chain; };
  // the full chain
  let c = chainOf([...head, chat(W), order(W, '따름', 3), planRes(3, 'farm SeedA 5 rect:5,5,6,6 mode=plant'), ...done, gs('s1.30', 'gather:Wood')]);
  ok(c?.fixed && c.fixed.chat.text === W && c.fixed.seg.where === 'rect:5,5,6,6', 'the full chain: 따름 -> accepted set answer of that report planning the same work elsewhere -> done there');
  // the answer's own run, in the order the mod writes it: order -> goal_start of the run it set -> plan_result (run = that run) -> goal_end
  const own = [chat(W), order(W, '따름', 3), gs('s1.6', 'farm:SeedA', { mode: 'plant', where: 'rect:5,5,6,6', source: 'llm:claude#3' }), planRes(3, 'farm SeedA 5 rect:5,5,6,6 mode=plant'),
    ge('s1.6', 'farm:SeedA', 'completed', { mode: 'plant', where: 'rect:5,5,6,6', acts: [{ act: 'farm.plant', item: 'SeedA', where: 'rect:5,5,6,6', ok: 4, fail: 0, tiles: [[5, 5], [6, 5], [5, 6], [6, 6]], tilesets: { Dirt: 4 } }] })];
  const ownRun = (evs) => evs.map((e) => (e.kind === 'plan_result' ? { ...e, run: 's1.6' } : e));
  c = chainOf([...head, ...ownRun(own), gs('s1.30', 'gather:Wood')]);
  ok(c?.fixed && c.fixed.seg.run === 's1.6' && c.open.length === 0 && !c.doneElse, 'the run the answer set itself (its goal_start written just before the plan_result, the plan_result carrying its run): the words that led to success', JSON.stringify(c && { fixed: c.fixed?.seg?.run, open: c.open.length, doneElse: c.doneElse?.run }));
  c = chainOf([...head, ...own, gs('s1.30', 'gather:Wood')]);
  ok(c?.fixed && c.fixed.seg.run === 's1.6' && c.open.length === 0, '…and with no run on the plan_result: the goal_start between the order and it', JSON.stringify(c && { fixed: c.fixed?.seg?.run, open: c.open.length }));
  {
    const so = storeOf([...head, ...ownRun(own), gs('s1.30', 'gather:Wood')]);
    const t = factsText(failGroups(so, step('plant', 'SeedA', 'farm'), { plots: FIELD }), { store: so, nowSec: 1_800_000_100, hostName: 'Lu' });
    ok(t.includes(`· 바로잡아 성공으로 이어진 말: `) && t.includes(`"${W}" — 따름(보고 3). 그 답의 계획 "farm SeedA 5 rect:5,5,6,6 mode=plant" → 완료: rect:5,5,6,6에서 4칸 심음(땅 Dirt 4칸).`) && !t.includes('해결 못 함') && !t.includes('[r:'), 'its words: led to success, the tiles and their ground (no [r:...])', t);
  }
  // two groups of another where over the same tiles, with the same words: the second names the tiles and the words as the first's
  {
    const two = [gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'rect:0,0,1,0' }), rangeFail('s1.1', 'rect:0,0,1,0', [[0, 0, 'Crystal'], [1, 0, 'Crystal']], { why: '범위 작업 끝 — mode plant, rect:0,0,1,0 안 할 칸 0' }), ge('s1.1', 'farm:SeedA', 'replaced'),
      gs('s1.4', 'farm:SeedA', { mode: 'plant', where: 'farm' }), rangeFail('s1.4', 'farm', [[0, 0, 'Crystal'], [1, 0, 'Crystal'], [2, 0, 'Crystal']]), ge('s1.4', 'farm:SeedA', 'replaced'),
      ...ownRun(own), gs('s1.30', 'gather:Wood')];
    const st = storeOf(two);
    const gg = failGroups(st, step('plant', 'SeedA', 'farm'), { plots: FIELD });
    const t = factsText(gg, { store: st, nowSec: 1_800_000_100, hostName: 'Lu' });
    const fixedLines = t.split('\n').filter((l) => l.includes('바로잡아 성공으로 이어진 말'));
    const rendered = renderFacts(gg, { store: st, nowSec: 1_800_000_100, hostName: 'Lu', world: 'w0a', member: 'claude' });
    const shownTwo = collectShown({ world: 'w0a', member: 'claude', carriedRefs: rendered.refs });
    ok(gg.length === 2 && gg.every((g) => g.chain.fixed) && t.includes('땅이 맞지 않아 뺀 칸: (0,0) (1,0) (2,0), 모두 Crystal.') && t.includes('땅이 맞지 않아 뺀 칸: 위 기록과 같은 칸 2칸, 모두 Crystal.')
      && fixedLines.length === 2 && fixedLines[0].includes('→ 완료: rect:5,5,6,6에서 4칸 심음') && fixedLines[1] === '  · 바로잡아 성공으로 이어진 말: 위 기록에 적은 보고 3의 말과 같음.' && gg.every((g) => isGroupShown(shownTwo, g, { world: 'w0a', member: 'claude' })),
      'the same tiles and words in two groups: written once, the later group names them as the earlier (both backed by structured refs)', t);
  }
  // the earlier group told some tiles only as "외 n칸": the later counts as "같은" only the tiles it showed by coordinates; a changed
  // ground the earlier group told is named as that one, not left out
  {
    const five = [[0, 0, 'Crystal'], [1, 0, 'Crystal'], [2, 0, 'Crystal'], [5, 5, 'Crystal'], [6, 5, 'Crystal']];
    const fix = { kind: 'act', run: null, d: { v: 1, act: 'farm.groundfix', res: 'ok', target: { type: 'tile', name: '밭 바닥', where: '' }, tile: [6, 5], state: { tileset: 'Dirt', was: 'Crystal' }, why: 'Crystal→Dirt', why_code: 'groundfix' } };
    const st = storeOf([gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'rect:5,5,6,5' }), rangeFail('s1.1', 'rect:5,5,6,5', [[5, 5, 'Crystal'], [6, 5, 'Crystal']], { why: '범위 작업 끝 — rect:5,5,6,5 안 할 칸 0' }), ge('s1.1', 'farm:SeedA', 'replaced'),
      gs('s1.4', 'farm:SeedA', { mode: 'plant', where: 'farm' }), rangeFail('s1.4', 'farm', five), ge('s1.4', 'farm:SeedA', 'replaced'), fix, gs('s1.8', 'gather:Wood')]);
    const gg = failGroups(st, step('plant', 'SeedA', 'farm'), { plots: FIELD });
    const t = factsText(gg, { store: st, nowSec: 1_800_000_100 });
    const ls = t.split('\n');
    ok(gg.length === 2 && t.includes('땅이 맞지 않아 뺀 칸: (0,0) (1,0) (2,0) 외 1칸, 모두 Crystal.') && t.includes('땅이 맞지 않아 뺀 칸: (5,5), 모두 Crystal.') && !t.includes('위 기록과 같은 칸 1칸, 모두')
      && ls.filter((l) => l === '  지금 달라짐: (6,5) 땅 Dirt로 바뀜').length === 1 && ls.filter((l) => l === '  지금 달라짐: 위 기록과 같은 칸 1칸').length === 1,
      'a tile told only in "외 n칸" is written again by coordinates (not "같은"); a changed ground told above is named as that one', t);
  }
  // transient tool failure: skipped under persistentOnly=true, readable under persistentOnly=false (resultHostChain path)
  {
    const st = storeOf([gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }), rangeFail('s1.1', 'farm', [[0, 0, 'Crystal'], [1, 0, 'Crystal']], { why: '대상 2칸이 있으나 실행할 도구·씨앗·물이 맞지 않음(씨앗 가방 0)', why_code: 'tool' }), ge('s1.1', 'farm:SeedA', 'replaced'), gs('s1.4', 'gather:Wood')]);
    const ggPersist = failGroups(st, step('plant', 'SeedA', 'farm'), { plots: FIELD });
    const ggAll = failGroups(st, step('plant', 'SeedA', 'farm'), { plots: FIELD, persistentOnly: false });
    const t = factsText(ggAll, { store: st, nowSec: 1_800_000_100 });
    ok(ggPersist.length === 0 && ggAll.length === 1 && ggAll[0].tiles.length === 0 && !t.includes('땅이 맞지 않아 뺀 칸') && t.includes('씨앗 가방 0'),
      'transient tool failure: skipped under persistentOnly=true, available under persistentOnly=false with no tile', t);
  }
  // another run of another work between the order and the plan_result is not the answer's run
  c = chainOf([...head, chat(W), order(W, '따름', 3), gs('s1.6', 'farm:SeedA', { mode: 'plant', where: 'rect:5,5,6,6' }), { ...planRes(3, 'farm SeedA 5 rect:5,5,6,6 mode=plant'), run: 's1.9' }, ge('s1.6', 'farm:SeedA', 'completed', { mode: 'plant', where: 'rect:5,5,6,6' }), gs('s1.30', 'gather:Wood')]);
  ok(c && !c.fixed && c.open.length === 1, 'a segment before the plan_result of a run that is not the plan_result\'s run is no link');
  // (f) another session's plan_result with the same report number
  c = chainOf([...head, chat(W), order(W, '따름', 3), planRes(3, 'farm SeedA 5 rect:5,5,6,6 mode=plant', {}, 's2'), ...done, gs('s1.30', 'gather:Wood')]);
  ok(c && !c.fixed && c.doneElse?.where === 'rect:5,5,6,6', '(f) report numbers start over each join: another session\'s report 3 is no link (the work done elsewhere is still told as such)');
  c = chainOf([...head, chat(W), order(W, '따름', 3), planRes(3, 'farm SeedA 5 rect:5,5,6,6 mode=plant', { result: 'dropped' }), ...done, gs('s1.30', 'gather:Wood')]);
  ok(c && !c.fixed, '(f) a dropped answer is no link');
  // (g) a followed order of other work
  const M = '@Claude 구리 캐 와';
  c = chainOf([...head, chat(M), order(M, '따름', 3), planRes(3, 'mine CopperOre 10'), ...done, gs('s1.30', 'gather:Wood')]);
  ok(c && !c.fixed && c.open.length === 0, '(g) a followed order whose answer planned other work (mine Copper) is not attached');
  // answered only, no order
  c = chainOf([...head, chat(W), order(W, '답함', 3), planRes(3, 'farm SeedA 5 rect:5,5,6,6 mode=plant'), ...done, gs('s1.30', 'gather:Wood')]);
  ok(c && !c.fixed && c.open.length === 0, 'words only answered (답함) are no link');
  c = chainOf([...head, chat(W), planRes(3, 'farm SeedA 5 rect:5,5,6,6 mode=plant'), ...done, gs('s1.30', 'gather:Wood')]);
  ok(c && !c.fixed, 'words with no order are no link');
  // the same words said twice: the order goes with the nearest chat before it
  c = chainOf([...head, chat(W), chat(W), order(W, '따름', 3), planRes(3, 'farm SeedA 5 rect:5,5,6,6 mode=plant'), ...done, gs('s1.30', 'gather:Wood')]);
  ok(c?.fixed && c.fixed.chat.id === 5, 'the same words said twice: the order is paired with the nearest one before it', c?.fixed?.chat.id);
  // the answer planned the same work at the same place (a failed tile in its where): followed, not solved then
  c = chainOf([...head, chat('@Claude 다시 해 봐'), order('@Claude 다시 해 봐', '따름', 3), planRes(3, 'farm SeedA 5 farm mode=plant'), chat(W), order(W, '따름', 4), planRes(4, 'farm SeedA 5 rect:5,5,6,6 mode=plant'), ...done, gs('s1.30', 'gather:Wood')]);
  ok(c?.fixed && c.open.length === 1 && c.open[0].chat.text === '@Claude 다시 해 봐', '"따랐으나 그때 해결 못 함": followed, its answer planned the same work (again at the failed tiles) — before the fix');
  const st = storeOf([...head, chat('@Claude 다시 해 봐'), order('@Claude 다시 해 봐', '따름', 3), planRes(3, 'farm SeedA 5 farm mode=plant'), gs('s1.30', 'gather:Wood')]);
  const txt = factsText(failGroups(st, step('plant', 'SeedA', 'farm'), { plots: FIELD }), { store: st, nowSec: 1_800_000_100, hostName: 'Lu' });
  ok(txt.includes('· 따랐으나 그때 해결 못 함:') && txt.includes('"@Claude 다시 해 봐" — 따름(보고 3)') && !txt.includes('바로잡아'), 'no fix yet: the followed words with the same work are told as not solved then', txt);
  c = chainOf([...head, ...done, gs('s1.30', 'gather:Wood')]);
  ok(c && !c.fixed && c.doneElse?.run === 's1.20' && factsText(failGroups(storeOf([...head, ...done, gs('s1.30', 'gather:Wood')]), step('plant', 'SeedA', 'farm'), { plots: FIELD }), { store: storeOf([...head, ...done, gs('s1.30', 'gather:Wood')]), nowSec: 1_800_000_100 }).includes('- 그 뒤 같은 일이 된 기록: 완료: rect:5,5,6,6에서 끝남'),
    'no words: the same work done elsewhere after the failure is told');
}

console.log('6. structured prompt exposure (collectShown / isGroupShown)');
{
  const crystal = [[0, 0, 'Crystal'], [1, 0, 'Crystal']];
  const st = storeOf([
    gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }),
    rangeFail('s1.1', 'farm', crystal),
    ge('s1.1', 'farm:SeedA', 'replaced'),
    gs('s1.2', 'farm:SeedA', { mode: 'plant', where: 'farm' }),
    rangeFail('s1.2', 'farm', crystal),
    ge('s1.2', 'farm:SeedA', 'replaced'),
    gs('s1.4', 'gather:Wood'),
  ]);
  const g = failGroups(st, step('plant', 'SeedA', 'farm'), { plots: FIELD })[0];
  const oldId = g.fails[0].row.id, latestId = g.fails.at(-1).row.id;
  ok(oldId !== latestId && oldId > 0 && latestId > oldId, 'group has older and latest act IDs');
  for (const [label, shown] of [
    ['report', collectShown({ world: 'w0a', member: 'claude', reportRefs: [{ id: latestId }] })],
    ['pf', collectShown({ world: 'w0a', member: 'claude', pfRefs: [{ id: latestId }] })],
    ['front', collectShown({ world: 'w0a', member: 'claude', frontRefs: [{ id: latestId }] })],
    ['carried', collectShown({ world: 'w0a', member: 'claude', carriedRefs: [{ id: latestId, world: 'w0a', member: 'claude' }] })],
    ['sent recall round', collectShown({ world: 'w0a', member: 'claude', rounds: [{ sent: true, failRefs: [{ id: latestId }] }] })],
  ]) {
    ok(isGroupShown(shown, g, { world: 'w0a', member: 'claude' }), `latest act id exposed via ${label} marks group seen`);
  }
  ok(!isGroupShown(null, g, { world: 'w0a', member: 'claude' }), 'missing shown object fails closed');
  ok(!isGroupShown(collectShown({ world: 'w0a', member: 'claude', reportRefs: [{ id: oldId }] }), g, { world: 'w0a', member: 'claude' }),
    'older act ID with identical cause does not hide newer failure');
  ok(!isGroupShown(collectShown({ world: 'w0a', member: 'claude', rounds: [{ sent: false, failRefs: [{ id: latestId }] }] }), g, { world: 'w0a', member: 'claude' }),
    'unsent recall round does not count as exposed');
  ok(!isGroupShown(collectShown({ world: 'w0a', member: 'gpt', reportRefs: [{ id: latestId }] }), g, { world: 'w0a', member: 'claude' })
    && !isGroupShown(collectShown({ world: 'other', member: 'claude', reportRefs: [{ id: latestId }] }), g, { world: 'w0a', member: 'claude' })
    && !isGroupShown(collectShown({ world: 'w0a', member: 'claude', carriedRefs: [{ id: latestId, world: 'w0a', member: 'gpt' }] }), g, { world: 'w0a', member: 'claude' }),
    'wrong world or member never suppresses re-ask');
  ok(!isGroupShown(collectShown({ world: 'w0a', member: 'claude', reportRefs: [null, {}, { id: 0 }, { id: -1 }, { id: String(latestId) }, { id: 1.5 }] }), g, { world: 'w0a', member: 'claude' }),
    'malformed or non-positive act IDs are rejected');
}

console.log('7. the act rows and the recall line (j)');
{
  const d = { v: 1, act: 'farm.plant', key: 'farm:SeedA', item: 'SeedA', step_item: 'SeedA', res: 'fail', target: { type: 'area', name: '공용 밭', where: 'farm', rect: [0, 0, 1, 0] }, tile: [0, 0], state: { cut: { Crystal: 2 }, cut_tiles: [[0, 0, 'Crystal'], [1, 0, 'Crystal']], cut_more: 1, seed_grounds: ['Dirt'] }, why: '범위 안 심을 빈 칸 0(빈 칸 3)', why_code: '0' };
  const r = { ...actOf(d), tile: [0, 0] };
  ok(r.act === 'farm.plant' && r.target.where === 'farm' && r.state.cutTiles.length === 2 && r.state.cutMore === 1 && r.whyCode === '0', 'actOf: the act, target, state (cut tiles, the rest counted) and why');
  ok(actText(r) === 'farm.plant SeedA 막힘 (where farm) — 범위 안 심을 빈 칸 0(빈 칸 3) · 뺀 칸 3(Crystal)', '(j) the recall line of a range failure preserves parenthesized detail', actText(r));
  const t = { ...actOf({ act: 'farm.water', item: '', res: 'fail', target: { type: 'tile', where: 'rect:0,0,3,3' }, state: { tileset: 'Dirt' }, why: '가지 못함(길 없음)' }), tile: [2, 3] };
  ok(actText(t) === 'farm.water 막힘 (where rect:0,0,3,3) — 가지 못함(길 없음) · 칸 (2,3) 땅 Dirt', 'the recall line of a tile failure preserves parenthesized detail', actText(t));
  const gf = { ...actOf({ act: 'farm.groundfix', res: 'ok', target: { type: 'tile' }, state: { tileset: 'Dirt', was: 'Crystal' } }), tile: [1, 0] };
  ok(actText(gf) === 'farm.groundfix 땅 바뀜 (1,0) Crystal→Dirt', 'the recall line of a ground fix');
  const st = storeOf([gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }), ge('s1.1', 'farm:SeedA', 'completed', { mode: 'plant', where: 'farm', acts: [{ act: 'farm.plant', item: 'SeedA', where: 'farm', ok: 1, fail: 0, tiles: [[0, 0]], tilesets: { Dirt: 1 } }], acts_fail_more: 2 })]);
  const u = st.run('s1.1');
  ok(u.mode === 'plant' && u.where === 'farm' && u.acts[0].tiles[0][0] === 0 && u.acts[0].tilesets.Dirt === 1 && u.actsFailMore === 2, 'a run\'s mode, where, acts and acts_fail_more read from its goal_end');
  // the database's reading (DbIndex.addDb) of the same act and goal_end gives the same rows as the file's (MemIndex.add)
  const fileIdx = new MemIndex(path.join(TMP, 'nofile'), null), dbIdx = new DbIndex(path.join(TMP, 'nofile'), null);
  const evs = [{ id: 1, sess: 's1', t: 5, play: 1, kind: 'act', run: 's1.1', ents: ['item:SeedA'], src: 'game', d: { ...d } }, { id: 2, sess: 's1', t: 6, play: 2, kind: 'goal_end', run: 's1.1', ents: [], src: 'game', d: { run: 's1.1', sess: 's1', key: 'farm:SeedA', outcome: 'completed', mode: 'plant', where: 'farm', acts: [{ act: 'farm.plant', item: 'SeedA', where: 'farm', ok: 1, fail: 1, tiles: [[0, 0]] }] } }];
  for (const e of evs) { fileIdx.add(e); dbIdx.addDb({ sid: e.id, sess: e.sess, t: e.t, play: e.play, kind: e.kind, run: e.run, src: e.src, schema: 'exp.d/1', payload: JSON.stringify(e.d), ents: e.ents, about: [], plan: [], place: e.d.tile ? { x: e.d.tile[0], y: e.d.tile[1], cx: 0, cy: 0 } : null }); }
  ok(JSON.stringify(fileIdx.ev[0]) === JSON.stringify(dbIdx.ev[0]) && JSON.stringify(fileIdx.runs.get('s1.1')) === JSON.stringify(dbIdx.runs.get('s1.1')), 'the database store reads the act row and the run acts the same as the files', JSON.stringify([fileIdx.ev[0], dbIdx.ev[0]]).slice(0, 600));
  const old = storeOf([gs('s1.1', 'farm:SeedA'), ge('s1.1', 'farm:SeedA', 'completed')]);
  const u0 = old.run('s1.1'), r0 = old.rows().find((x) => x.kind === 'goal_start');
  ok(!('mode' in u0) && !('acts' in u0) && !('where' in u0) && !('mode' in r0) && !('where' in r0), 'an older run and goal_start read with no new field (actlog.off: the rows as before)');
}

console.log('8. one decision (k): asked, kept, the log');
const plotsCase = fs.readFileSync(path.join(CASE, '..', 'farm-plots.json'), 'utf8');
function caseCtx() {
  const dir = path.join(TMP, `case${++nDir}`, 'claude');
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, '..', 'farm-plots.json'), plotsCase);
  fs.copyFileSync(path.join(CASE, 'events.jsonl'), path.join(dir, 'events.jsonl'));
  const idx = new MemIndex(dir, null); idx.refresh();
  return { store: new FileStore(idx, {}), recvAt: (1795868209 + 3 * 86400) * 1000 };
}
const FIRST = { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm', count: 20 }, say: '원기베리 심을게!', standing: [{ text: '농사 맡기' }] };
const SECOND = { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'rect:-18,-5,-12,1', count: 18 }, say: '흙 밭에 심을게!', standing: [{ text: '농사 맡기' }] };
async function decide({ noPathLive, first = FIRST, reply = SECOND, chatOk = true, p90 = 10, deadlineMs = 120000, aborted = () => false, fr = null, logsDir = path.join(TMP, 'logs'), baseTurn = '보고 …', ctx = caseCtx(), member = 'claude', rounds = [], shown = null } = {}) {
  fs.mkdirSync(logsDir, { recursive: true });
  fr = fr || createFailRecheck({ logsDir });
  const loop = { answer: { ...first }, last: { ok: true, text: JSON.stringify(first) }, calls: [{ ok: true, ms: 5000 }], rounds, prefetch: null };
  const turns = [];
  const chat = async (turn, sec) => { turns.push({ turn, sec }); return chatOk ? { ok: true, text: typeof reply === 'string' ? reply : JSON.stringify(reply), ms: 6000 } : { ok: false, text: '', ms: 1, detail: 'cli down' }; };
  const t0 = Date.now();
  const h = fr.on(member) ? await fr.run({ noPathLive, loop, chat, baseTurn, budget: 2, recvAt: t0, deadlineMs, p90Sec: p90, aborted, member, world: 'w0a', key: `w0a/${member}`, ctx, reportId: 20, trigger: 'action_replan', hostName: '1', shown }) : null;
  return { h, loop, turns, fr, logsDir };
}
{
  const { h, loop, turns, logsDir } = await decide();
  ok(h && turns.length === 1 && turns[0].turn.includes('\n너의 앞선 답: ' + JSON.stringify({ ...FIRST })) && turns[0].turn.includes('바로잡아 성공으로 이어진 말') && turns[0].turn.endsWith(REASK_END),
    'a set answer of where farm: asked once more, its first answer and the facts in the turn', turns[0]?.turn.slice(-400));
  ok(loop.answer.goal.where === 'rect:-18,-5,-12,1' && loop.calls.length === 2 && loop.calls[1].fail_reask === true, 'the second answer replaces the first; the call is on loop.calls (fail_reask)');
  ok(h.facts && !h.facts.includes('너의 앞선 답') && !h.facts.includes(REASK_END) && h.facts.startsWith('지난 실패 사실'), '(k) the role check\'s turn gets the facts block only (no second "앞선 답")');
  const b = h.done(true);
  ok(b.groups === 1 && b.reasked && b.reask_ok && b.changed === true && b.kept_place === false && b.facts_chars > 100 && typeof b.find_ms === 'number', 'plan.jsonl\'s fail_recheck: groups, reasked, changed, kept_place, facts chars, find ms', JSON.stringify(b));
  const lastLog = () => JSON.parse(fs.readFileSync(path.join(logsDir, LOG_FILE), 'utf8').trim().split('\n').pop());
  const line = lastLog();
  ok(!('reask_answer' in line), 'the raw second answer is absent by default');
  const diagnostic = await decide({ fr: createFailRecheck({ logsDir, logAnswer: () => true }) });
  diagnostic.h.done(true);
  ok(lastLog().reask_answer === JSON.stringify(SECOND).slice(0, 2000), 'diagnostics record the second answer');
  const throwing = await decide({ fr: createFailRecheck({ logsDir, logAnswer: () => { throw new Error('diag boom'); } }) });
  throwing.h.done(true);
  const logged = lastLog();
  ok(throwing.loop.answer.goal.where === SECOND.goal.where && logged.reask_ok === true && !('error' in logged) && !('reask_answer' in logged),
    'a diagnostic exception leaves the second answer in place without logging it or reporting an error');
  ok(line.groups[0].chain.fixed === 113 && line.groups[0].runs[0] === 'e189d933.102' && line.first.goal.where === 'farm' && line.final.goal.where === 'rect:-18,-5,-12,1' && line.asked_groups.length === 1 && line.went === true,
    'logs/fail-recheck.jsonl: the groups (runs, chain), the first and final goal / plan, asked groups (R4: counted per group from these lines)', JSON.stringify(line).slice(0, 400));
  const same = await decide({ reply: FIRST });
  const sb = same.h.done(true);
  ok(sb.changed === false && sb.kept_place === true && !JSON.parse(fs.readFileSync(path.join(same.logsDir, LOG_FILE), 'utf8').trim().split('\n').pop()).lasting_diff, 'the same answer written again: not changed, kept_place (still the failed tiles), no lasting difference');
  const drop = await decide({ reply: { ...SECOND, standing: [] } });
  drop.h.done(true);
  ok(JSON.parse(fs.readFileSync(path.join(drop.logsDir, LOG_FILE), 'utf8').trim().split('\n').pop()).lasting_diff?.includes('standing'), '(k) a second answer that dropped the standing: the log says the lasting fields differ');
  // every decision that picks it is asked again (no cap, 확정 Q4)
  const fr = createFailRecheck({ logsDir: path.join(TMP, 'logs-q4') });
  const one = await decide({ fr }), two = await decide({ fr });
  ok(one.turns.length === 1 && two.turns.length === 1, 'no cap: the next decision with the same plan is asked again');
}

console.log('9. not asked');
{
  const none = async (o, what) => { const r = await decide(o); ok(r.h === null && r.turns.length === 0, what); return r; };
  await none({ first: { ...FIRST, decision: 'keep' } }, 'keep / hold / ask: not asked (set only)');
  await none({ first: { decision: 'set', goal: { do: 'farm', item: 'HeartBerrySeed', where: 'farm' } } }, '(i) a farm step with no mode: not asked');
  await none({ first: { ...FIRST, goal: { ...FIRST.goal, where: 'rect:-18,-5,-12,1' } } }, 'a where that holds none of the failed tiles: not asked');
  await none({ first: { ...FIRST, goal: { ...FIRST.goal, item: undefined } } }, '(i) an item-less plant step does not meet the HeartBerrySeed failure');
  await none({ ctx: null }, 'no memory context: not asked');
  await none({ fr: createFailRecheck({ on: () => false }) }, 'switched off (config / fail-recheck.off): nothing');
  await none({ fr: createFailRecheck({ members: ['gpt'] }) }, 'a member left out of failRecheck.members: nothing');
  const caseActId = failGroups(caseStore(), step('plant', 'HeartBerrySeed', 'farm'), { plots: CASE_PLOTS })[0].fails.at(-1).row.id;
  const textOnly = await decide({ baseTurn: '보고: 씨앗 심기 HeartBerrySeed · 공용 밭: 범위 안 심을 빈 칸 0(빈 칸 6, 씨앗 가방 20, 빈 칸 6칸은 Crystal — HeartBerrySeed는 Dirt·Grass에서만 자람)' });
  ok(textOnly.h && textOnly.turns.length === 1, 'text alone without structured exposure ref still re-asks');
  const pre = await decide({ shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: [{ id: caseActId }, { id: caseActId }] }) });
  ok(pre.h && pre.turns.length === 0 && pre.h.done(true).not_asked === 'present' && pre.h.log.present === 1,
    'structured report fail_refs marks failure present once (duplicate exposure counted once)');
  const unsentRecall = await decide({ rounds: [{ request: [{ q: 'about', target: 'HeartBerrySeed' }], result: `[e:${caseActId}] …`, sent: false, failRefs: [{ id: caseActId }] }],
    shown: collectShown({ world: 'w0a', member: 'claude', rounds: [{ sent: false, failRefs: [{ id: caseActId }] }] }) });
  ok(unsentRecall.h && unsentRecall.turns.length === 1, 'unsent recall round does not suppress re-ask');
  const sentRounds = [{ request: [{ q: 'about', target: 'HeartBerrySeed' }], result: `[e:${caseActId}] …`, sent: true, failRefs: [{ id: caseActId }] }];
  const inRecall = await decide({ rounds: sentRounds, shown: collectShown({ world: 'w0a', member: 'claude', rounds: sentRounds }) });
  ok(inRecall.h && inRecall.turns.length === 0 && inRecall.h.done(true).not_asked === 'present',
    'sent recall round with structured failRefs counts as exposed');
}

console.log('10. no time, a bad second answer, the mod gone');
{
  const fr = createFailRecheck({ logsDir: path.join(TMP, 'logs-carry') });
  const slow = await decide({ fr, p90: 70, deadlineMs: 60000 });
  ok(slow.turns.length === 0 && slow.loop.answer.goal.where === 'farm' && slow.h.done(true).not_asked === 'no_time', 'no time for one more call (lastCallSec < p90): the first answer stays');
  const carried = fr.takeCarried('w0a/claude');
  ok(carried.text.startsWith('지난 판단에서 묻지 못한 지난 실패 사실') && carried.text.includes('바로잡아 성공으로 이어진 말') && carried.refs.length === 1 && fr.takeCarried('w0a/claude').text === '', 'the facts and refs go to the member\'s next turn, once');
  const nextTextOnly = await decide({ fr, baseTurn: `보고 …\n\n${carried.text}` });
  ok(nextTextOnly.h && nextTextOnly.turns.length === 1, 'carried text alone without structured carriedRefs still re-asks');
  const next = await decide({ fr, baseTurn: `보고 …\n\n${carried.text}`, shown: collectShown({ world: 'w0a', member: 'claude', carriedRefs: carried.refs }) });
  ok(next.h && next.turns.length === 0 && next.h.done(true).not_asked === 'present', 'the next decision with carried refs: present, not asked again');
  let t = 0; const old = createFailRecheck({ logsDir: path.join(TMP, 'logs-ttl'), now: () => Date.now() + t });
  await decide({ fr: old, p90: 70, deadlineMs: 60000 }); t = 31 * 60000;
  ok(old.takeCarried('w0a/claude').text === '', 'a carried block older than 30 minutes is dropped');
  for (const [reply, what] of [['{"decision":"recall","recall":[{"q":"about","target":"x"}]}', 'a recall'], ['not json', 'no JSON'], ['{"decision":"set","goal":{"do":"farm","mode":"dig"}}', 'an answer the shape check refuses']]) {
    const fr2 = createFailRecheck({ logsDir: path.join(TMP, 'logs-bad') });
    const r = await decide({ fr: fr2, reply });
    const b = r.h.done(true);
    ok(r.turns.length === 1 && r.loop.answer.goal.where === 'farm' && b.reask_ok === false && b.next_turn && fr2.takeCarried('w0a/claude').text.includes('지난 실패'), `${what} as the second answer: the first stays, the facts go to the next turn`);
  }
  const cli = await decide({ chatOk: false });
  ok(cli.loop.answer.goal.where === 'farm' && cli.h.done(true).reask_ok === false, 'the second call failed: the first answer stays');
  let n = 0; const gone = await decide({ aborted: () => ++n > 0 });
  ok(gone.loop.error === 'aborted' && !gone.loop.answer && gone.h.done(false).not_asked === 'aborted', 'the mod closed the connection during the call: the decision ends as aborted (as the role check)');
}

console.log('11. kept_place, the off-file name');
{
  const store = caseStore();
  const g = failGroups(store, step('plant', 'HeartBerrySeed', 'farm'), { plots: CASE_PLOTS });
  ok(keptPlace({ decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'tile:-6,-10' } }, g, CASE_PLOTS) && !keptPlace({ decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'rect:-18,-5,-12,1' } }, g, CASE_PLOTS),
    'kept_place: an answer still taking a failed tile');
  ok(OFF_FILE === 'fail-recheck.off' && LOG_FILE === 'fail-recheck.jsonl', 'the switch file and the log file');
  const t0 = performance.now(); for (let i = 0; i < 20; i++) failGroups(store, step('plant', 'HeartBerrySeed', 'farm'), { plots: CASE_PLOTS }); const ms = (performance.now() - t0) / 20;
  ok(ms < 20, `finding, stale and chain on the case records: ${ms.toFixed(2)} ms a decision (< 20 ms)`);
}

console.log('12. done elsewhere by ok tiles, a large record');
{
  // the same work done elsewhere in a run that did not end completed: its ok tiles there count
  const st = storeOf([gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }), rangeFail('s1.1', 'farm', [[0, 0, 'Crystal']]), ge('s1.1', 'farm:SeedA', 'replaced'),
    gs('s1.4', 'farm:SeedA', { mode: 'plant', where: 'rect:5,5,6,6' }), ge('s1.4', 'farm:SeedA', 'replaced', { mode: 'plant', where: 'rect:5,5,6,6', acts: [{ act: 'farm.plant', item: 'SeedA', where: 'rect:5,5,6,6', ok: 2, fail: 0, tiles: [[5, 5], [6, 5]], tilesets: { Dirt: 2 } }] }), gs('s1.6', 'gather:Wood')]);
  const g = failGroups(st, step('plant', 'SeedA', 'farm'), { plots: FIELD });
  const t = factsText(g, { store: st, nowSec: 1_800_000_100 });
  ok(g[0]?.chain.doneElse?.run === 's1.4' && t.includes('- 그 뒤 같은 일이 된 기록: 완료 아님: rect:5,5,6,6에서 2칸 심음(땅 Dirt 2칸)'), 'a run elsewhere that did the work (ok tiles) but ended replaced is told as done elsewhere, not completed', t);
  // a large made-up record: 1,200 runs with 10 persistent failures of the same work each (62k events); one decision's finding stays short
  const ev = [];
  for (let r = 0; r < 1200; r++) {
    const run = `s1.big${r}`;
    ev.push(gs(run, 'farm:SeedA', { mode: 'plant', where: 'farm' }));
    for (let k = 0; k < 40; k++) ev.push({ kind: 'look', run, d: { x: k } });
    for (let k = 0; k < 10; k++) ev.push(rangeFail(run, 'farm', [[0, r % 50, 'Crystal']]));
    ev.push(ge(run, 'farm:SeedA', r % 3 ? 'replaced' : 'blocked', { mode: 'plant', where: 'farm', acts: [{ act: 'farm.plant', item: 'SeedA', where: 'farm', ok: 3, fail: 10, tiles: [[100 + r, 1], [101 + r, 1], [102 + r, 1]], tilesets: { Dirt: 3 } }] }));
  }
  const big = storeOf(ev);
  const plots = plotSet(Array.from({ length: 50 }, (_, i) => ({ x: 0, y: i })));
  const t0 = performance.now(); const gb = failGroups(big, step('plant', 'SeedA', 'farm'), { plots }); const ms = performance.now() - t0;
  ok(ev.length > 60000 && gb.length === 1 && gb[0].fails.length === 12000 && ms < 500, `a record of ${ev.length} events and 12,000 persistent failures of the same work: one decision's finding in ${ms.toFixed(0)} ms (< 500 ms; it grows with the events, not failures × events)`);
}

console.log('13. persistent-only reask, designated coord reask, way-memory.json parity & supplementation, resultHostChain, actText');
{
  // 13a. Designated coordinate persistent failure still reasks once and re-submitting same answer succeeds
  const desigFirst = { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'rect:-7,-10,-5,-10', count: 6 }, say: '지정 좌표 심기' };
  const rDesig = await decide({ first: desigFirst, reply: desigFirst });
  ok(rDesig.h && rDesig.turns.length === 1 && rDesig.loop.answer.goal.where === 'rect:-7,-10,-5,-10' && rDesig.h.done(true).kept_place === true,
    'designated coord persistent GroundMismatch: reasks once and allows same answer to run');

  // 13b. Transient failures (tool / nocan / noplot / no_change) trigger 0 extra calls in createFailRecheck.run()
  const transEvs = [
    gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }),
    rangeFail('s1.1', 'farm', [[0, 0, 'Crystal']], { why: '대상 1칸이 있으나 씨앗 부족', why_code: 'tool' }),
    ge('s1.1', 'farm:SeedA', 'blocked'),
    gs('s1.2', 'farm', { mode: 'water', where: 'farm' }),
    { kind: 'act', run: 's1.2', d: { v: 1, act: 'farm.water', key: 'farm', item: '', step_item: '', res: 'fail', target: { type: 'area', name: '공용 밭', where: 'farm' }, state: {}, why: '물뿌리개 없음', why_code: 'nocan' } },
    ge('s1.2', 'farm', 'blocked'),
    gs('s1.3', 'farm', { mode: 'hoe', where: 'rect:0,0,1,0' }),
    { kind: 'act', run: 's1.3', d: { v: 1, act: 'farm.hoe', key: 'farm', item: '', step_item: '', res: 'fail', target: { type: 'area', name: '범위', where: 'rect:0,0,1,0' }, state: {}, why: '일굴 칸 없음', why_code: 'noplot' } },
    ge('s1.3', 'farm', 'blocked'),
    gs('s1.4', 'gather:Wood'),
  ];
  const transStore = storeOf(transEvs, fieldTiles);
  const transCtx = { store: transStore, recvAt: Date.now() };
  const rTool = await decide({ ctx: transCtx, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'SeedA', where: 'farm', count: 5 } } });
  const rNocan = await decide({ ctx: transCtx, first: { decision: 'set', goal: { do: 'farm', mode: 'water', where: 'farm', count: 5 } } });
  const rNoplot = await decide({ ctx: transCtx, first: { decision: 'set', goal: { do: 'farm', mode: 'hoe', where: 'rect:0,0,1,0' } } });
  ok(rTool.h === null && rTool.turns.length === 0 && rNocan.h === null && rNocan.turns.length === 0 && rNoplot.h === null && rNoplot.turns.length === 0
    && !isPersistentFail({ target: { type: 'area' }, whyCode: 'tool', state: { cutTiles: [[0, 0, 'Crystal']] } })
    && !isPersistentFail({ target: { type: 'tile' }, tile: [0, 0], whyCode: 'no_change', state: {} }),
    'transient failures (tool/nocan/noplot/no_change): createFailRecheck.run() returns null with 0 extra LLM calls');

  // 13c. way-memory.json per-tile 1:1 release: 6 Crystal tiles, 1 releasedBy='ground' -> 1 changed + 5 live; all 6 released -> 0 groups
  const six = [[0, 0, 'Crystal'], [1, 0, 'Crystal'], [2, 0, 'Crystal'], [3, 0, 'Crystal'], [4, 0, 'Crystal'], [5, 0, 'Crystal']];
  const sixStore = storeOf([gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'rect:0,0,5,0' }), rangeFail('s1.1', 'rect:0,0,5,0', six), ge('s1.1', 'farm:SeedA', 'blocked'), gs('s1.2', 'gather:Wood')], six.map(([x, y]) => [x, y]));
  const writeWM = (dir, releasedSet) => {
    const n = 6;
    const rows = {
      version: 1, nextId: 10,
      id: [1, 2, 3, 4, 5, 6], kind: [2, 2, 2, 2, 2, 2], x: [0, 1, 2, 3, 4, 5], y: [0, 0, 0, 0, 0, 0],
      reason: [22, 22, 22, 22, 22, 22], sub: Array(n).fill('SeedA'),
      groundN: [1, 1, 1, 1, 1, 1], ground: [0, 0, 13, 1, 0, 13, 2, 0, 13, 3, 0, 13, 4, 0, 13, 5, 0, 13],
      blocks: Array(n).fill('Crystal 땅(SeedA 불가)'), words: Array(n).fill('Crystal 땅'),
      firstUnix: Array(n).fill(1_800_000_000), lastUnix: Array(n).fill(1_800_000_005), count: Array(n).fill(1),
      released: [0, 1, 2, 3, 4, 5].map((i) => releasedSet.has(i)),
      releasedUnix: [0, 1, 2, 3, 4, 5].map((i) => (releasedSet.has(i) ? 1_800_000_050 : 0)),
      releasedBy: [0, 1, 2, 3, 4, 5].map((i) => (releasedSet.has(i) ? 'ground' : '')),
    };
    fs.writeFileSync(path.join(dir, 'way-memory.json'), JSON.stringify(rows));
  };
  writeWM(sixStore.dir, new Set([2]));
  const wmParsed = readWayMemory(sixStore.dir);
  const gPart = failGroups(sixStore, step('plant', 'SeedA', 'rect:0,0,5,0'), { plots: plotSet(six.map(([x, y]) => ({ x, y }))) });
  const txtPart = factsText(gPart, { store: sixStore, nowSec: 1_800_000_100 });
  ok(wmParsed && wmParsed.length === 6 && typeof wmParsed[0].tiles[0][2] === 'string' && wmParsed[0].tiles[0][2] === 'Crystal'
    && gPart.length === 1 && gPart[0].tiles.length === 5 && gPart[0].fails[0].changed.length === 1 && gPart[0].fails[0].changed[0].x === 2
    && txtPart.includes('지금 달라짐: (2,0) 땅 다른 땅로 바뀜'),
    'way-memory.json 1:1 per-tile release: 1 of 6 Dirt -> 1 changed, 5 live, string ground name extracted from blocks');
  writeWM(sixStore.dir, new Set([0, 1, 2, 3, 4, 5]));
  const gNone = failGroups(sixStore, step('plant', 'SeedA', 'rect:0,0,5,0'), { plots: plotSet(six.map(([x, y]) => ({ x, y }))) });
  ok(gNone.length === 0, 'way-memory.json all 6 releasedBy=ground -> 0 false re-asks');

  // 13d. Standalone way-memory.json supplementation when events.jsonl has 0 failures (actlog.off): GroundMismatch + NoStand, first===-1 no crash
  const emptyEvStore = storeOf([gs('s1.1', 'gather:Wood'), ge('s1.1', 'gather:Wood', 'completed')], [[3, 4], [7, 8]]);
  fs.writeFileSync(path.join(emptyEvStore.dir, 'way-memory.json'), JSON.stringify({
    version: 1, nextId: 3,
    id: [1, 2], kind: [2, 2], x: [3, 7], y: [4, 8], reason: [22, 23], sub: ['SeedA', ''],
    groundN: [1, 0], ground: [3, 4, 13],
    blocks: ['Crystal 땅(SeedA 불가)', '옆에 설 칸 없음'], words: ['(3,4) Crystal 땅', '옆에 설 칸 없음'],
    firstUnix: [1_800_000_000, 1_800_000_000], lastUnix: [1_800_000_010, 1_800_000_010], count: [1, 1],
    released: [false, false], releasedUnix: [0, 0], releasedBy: ['', ''],
  }));
  const gSup = failGroups(emptyEvStore, step('plant', 'SeedA', 'rect:0,0,9,9'), { plots: plotSet([{ x: 3, y: 4 }, { x: 7, y: 8 }]) });
  const rSup = renderFacts(gSup, { store: emptyEvStore, nowSec: 1_800_000_050, world: 'w0a', member: 'claude', carried: true });
  const shownSup = collectShown({ world: 'w0a', member: 'claude', carriedRefs: rSup.refs });
  ok(gSup.length === 2 && gSup.every((g) => g.first === -1 && g.chain.fixed === null && g.chain.open.length === 0)
    && gSup[0].tiles[0][2] === 'Crystal' && rSup.refs.length === 2
    && gSup.every((g) => isGroupShown(shownSup, g, { world: 'w0a', member: 'claude' })),
    'way-memory.json standalone supplementation (0 act events): GroundMismatch + NoStand carry refs match cleanly', rSup.text);

  // 13d-2. N14 / T12: act-less way-memory carry (single & multi-row, same-second tie, cut behind 외 n칸, update, release)
  const wmStepGoal = { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'SeedA', where: 'rect:0,0,9,9', count: 5 } };
  const writeRawWM = (dir, obj) => fs.writeFileSync(path.join(dir, 'way-memory.json'), JSON.stringify(obj));
  const wmCarryStore = storeOf([gs('s1.1', 'gather:Wood'), ge('s1.1', 'gather:Wood', 'completed')], [[1, 1], [2, 1], [3, 1], [4, 1], [5, 1]]);
  // Multi-row same-second tie: id=10 (3 tiles) and id=12 (2 tiles, higher id wins latest, tiles 4th & 5th fall behind 외 2칸)
  writeRawWM(wmCarryStore.dir, {
    version: 1, nextId: 20,
    id: [10, 12], kind: [2, 2], x: [1, 4], y: [1, 1], reason: [22, 22], sub: ['SeedA', 'SeedA'],
    groundN: [3, 2], ground: [1, 1, 13, 2, 1, 13, 3, 1, 13, 4, 1, 13, 5, 1, 13],
    blocks: ['Crystal 땅', 'Crystal 땅'], words: ['', ''],
    firstUnix: [1_800_000_000, 1_800_000_000], lastUnix: [1_800_000_010, 1_800_000_010], count: [1, 1],
    released: [false, false], releasedUnix: [0, 0], releasedBy: ['', ''],
  });
  const frWmCut = createFailRecheck({ logsDir: path.join(TMP, 'logs-wm-cut') });
  const cutRes = await decide({ fr: frWmCut, ctx: { store: wmCarryStore, recvAt: 1_800_000_050_000 }, first: wmStepGoal, reply: wmStepGoal, deadlineMs: 1 });
  const cutCarried = frWmCut.takeCarried('w0a/claude');
  const cutNext = await decide({ fr: frWmCut, ctx: { store: wmCarryStore, recvAt: 1_800_000_060_000 }, first: wmStepGoal, reply: wmStepGoal,
    shown: collectShown({ world: 'w0a', member: 'claude', carriedRefs: cutCarried.refs }) });
  ok(cutRes.h?.log.not_asked === 'no_time' && cutCarried.text.includes('외 2칸') && cutCarried.refs.length === 0 && cutNext.turns.length === 1,
    'N14: when latest contributing row tiles are all hidden behind 외 n칸, no wm ref is emitted and next decision re-asks');

  // Latest row (id=12) has 2 tiles, first one (4,1) is within the 3 listed tiles -> ref carries only (4,1)
  writeRawWM(wmCarryStore.dir, {
    version: 1, nextId: 20,
    id: [10, 12], kind: [2, 2], x: [1, 4], y: [1, 1], reason: [22, 22], sub: ['SeedA', 'SeedA'],
    groundN: [2, 2], ground: [1, 1, 13, 2, 1, 13, 4, 1, 13, 5, 1, 13],
    blocks: ['Crystal 땅', 'Crystal 땅'], words: ['', ''],
    firstUnix: [1_800_000_000, 1_800_000_000], lastUnix: [1_800_000_010, 1_800_000_010], count: [1, 1],
    released: [false, false], releasedUnix: [0, 0], releasedBy: ['', ''],
  });
  const frWmOk = createFailRecheck({ logsDir: path.join(TMP, 'logs-wm-ok') });
  // Bad 2nd answer triggers carry
  await decide({ fr: frWmOk, ctx: { store: wmCarryStore, recvAt: 1_800_000_050_000 }, first: wmStepGoal, reply: 'not json' });
  const okCarried = frWmOk.takeCarried('w0a/claude');
  const wmShown = collectShown({ world: 'w0a', member: 'claude', carriedRefs: okCarried.refs });
  const wmSame = await decide({ fr: frWmOk, ctx: { store: wmCarryStore, recvAt: 1_800_000_060_000 }, first: wmStepGoal, reply: wmStepGoal, shown: wmShown });
  ok(okCarried.refs.length === 1 && okCarried.refs[0].wm?.id === 'wm:12' && okCarried.refs[0].wm.tiles.length === 1 && okCarried.refs[0].wm.tiles[0][0] === 4
    && wmSame.turns.length === 0 && wmSame.h?.log.not_asked === 'present',
    'N14: carried wm:<id> ref with shown contributing tile suppresses duplicate re-ask on next decision');
  // Same second count bump (count 1 -> 2) invalidates old carried ref
  writeRawWM(wmCarryStore.dir, {
    version: 1, nextId: 20,
    id: [10, 12], kind: [2, 2], x: [1, 4], y: [1, 1], reason: [22, 22], sub: ['SeedA', 'SeedA'],
    groundN: [2, 2], ground: [1, 1, 13, 2, 1, 13, 4, 1, 13, 5, 1, 13],
    blocks: ['Crystal 땅', 'Crystal 땅'], words: ['', ''],
    firstUnix: [1_800_000_000, 1_800_000_000], lastUnix: [1_800_000_010, 1_800_000_010], count: [1, 2],
    released: [false, false], releasedUnix: [0, 0], releasedBy: ['', ''],
  });
  const wmBumped = await decide({ fr: frWmOk, ctx: { store: wmCarryStore, recvAt: 1_800_000_060_000 }, first: wmStepGoal, reply: wmStepGoal, shown: wmShown });
  ok(wmBumped.turns.length === 1, 'N14: same-second count update on wm row prevents stale carried ref from suppressing');
  // Only previously hidden tile (5,1) left on id=12 -> old ref (which only showed (4,1)) does not suppress
  writeRawWM(wmCarryStore.dir, {
    version: 1, nextId: 20,
    id: [10, 12], kind: [2, 2], x: [1, 5], y: [1, 1], reason: [22, 22], sub: ['SeedA', 'SeedA'],
    groundN: [2, 1], ground: [1, 1, 13, 2, 1, 13, 5, 1, 13],
    blocks: ['Crystal 땅', 'Crystal 땅'], words: ['', ''],
    firstUnix: [1_800_000_000, 1_800_000_000], lastUnix: [1_800_000_010, 1_800_000_010], count: [1, 1],
    released: [false, false], releasedUnix: [0, 0], releasedBy: ['', ''],
  });
  const wmOnlyHidden = await decide({ fr: frWmOk, ctx: { store: wmCarryStore, recvAt: 1_800_000_060_000 }, first: wmStepGoal, reply: wmStepGoal, shown: wmShown });
  ok(wmOnlyHidden.turns.length === 1, 'N14: when only previously hidden tile remains, old carried wm ref does not suppress');
  // Released rows -> 0 groups, 0 re-asks
  writeRawWM(wmCarryStore.dir, {
    version: 1, nextId: 20,
    id: [10, 12], kind: [2, 2], x: [1, 5], y: [1, 1], reason: [22, 22], sub: ['SeedA', 'SeedA'],
    groundN: [2, 1], ground: [1, 1, 13, 2, 1, 13, 5, 1, 13],
    blocks: ['Crystal 땅', 'Crystal 땅'], words: ['', ''],
    firstUnix: [1_800_000_000, 1_800_000_000], lastUnix: [1_800_000_010, 1_800_000_010], count: [1, 1],
    released: [true, true], releasedUnix: [1_800_000_055, 1_800_000_055], releasedBy: ['ground', 'ground'],
  });
  const wmReleased = await decide({ fr: frWmOk, ctx: { store: wmCarryStore, recvAt: 1_800_000_060_000 }, first: wmStepGoal, reply: wmStepGoal });
  ok(wmReleased.h === null && wmReleased.turns.length === 0, 'N14: released way-memory rows produce no re-ask');

  // 13d-3. Numeric Act 4th tile pushed behind 외 1칸 must NOT emit carried ref -> next decision re-asks once
  const numCutEvents = [1, 2, 3, 4].flatMap((x) => [
    gs(`nc.${x}`, 'farm:SeedA', { mode: 'plant', where: 'farm' }),
    { kind: 'act', run: `nc.${x}`, d: { v: 1, act: 'farm.plant', key: 'farm:SeedA', item: 'SeedA', step_item: 'SeedA', res: 'fail',
      target: { type: 'tile', name: '심을 칸', where: 'farm' }, tile: [x, 1], state: { tileset: 'Dirt', dug: true }, why: '옆에 설 칸 없음', why_code: 'no_reach' } },
    ge(`nc.${x}`, 'farm:SeedA', 'blocked', { mode: 'plant', where: 'farm' }),
  ]);
  const numCutStore = storeOf(numCutEvents, [[1, 1], [2, 1], [3, 1], [4, 1]]);
  writeRawWM(numCutStore.dir, {
    version: 1, nextId: 10,
    id: [1, 2, 3, 4], kind: [2, 2, 2, 2], x: [1, 2, 3, 4], y: [1, 1, 1, 1], reason: [23, 23, 23, 23], sub: ['', '', '', ''],
    blocks: ['옆에 설 칸 없음', '옆에 설 칸 없음', '옆에 설 칸 없음', '옆에 설 칸 없음'], words: ['', '', '', ''],
    firstUnix: [1_800_000_000, 1_800_000_000, 1_800_000_000, 1_800_000_000], lastUnix: [1_800_000_010, 1_800_000_011, 1_800_000_012, 1_800_000_013],
    count: [1, 1, 1, 1], released: [false, false, false, false], releasedUnix: [0, 0, 0, 0], releasedBy: ['', '', '', ''],
  });
  const numCutGoal = { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'SeedA', where: 'farm', count: 4 } };
  const frNumCut = createFailRecheck({ logsDir: path.join(TMP, 'logs-num-cut') });
  const ncRes = await decide({ fr: frNumCut, ctx: { store: numCutStore, recvAt: 1_800_000_050_000 }, first: numCutGoal, reply: numCutGoal, deadlineMs: 1 });
  const ncCarried = frNumCut.takeCarried('w0a/claude');
  const ncNext = await decide({ fr: frNumCut, ctx: { store: numCutStore, recvAt: 1_800_000_060_000 }, first: numCutGoal, reply: numCutGoal,
    shown: collectShown({ world: 'w0a', member: 'claude', carriedRefs: ncCarried.refs }) });
  ok(ncRes.h?.log.not_asked === 'no_time' && ncCarried.text.includes('외 1칸') && !ncCarried.text.includes('(4,1)')
    && ncCarried.refs.length === 0 && ncNext.turns.length === 1,
    'numeric Act with latest 4th tile hidden behind 외 1칸 emits no carried ref and re-asks once next turn', JSON.stringify({ ncCarried, turns: ncNext.turns.length }));

  // 13d-4. Ambiguous back-reference ("위 기록과 같은 칸 1칸" when earlier row printed 2 tiles) must NOT emit wm ref; unique 1-of-1 DOES emit
  const ambigStore = storeOf([
    gs('am.1', 'farm:SeedB', { mode: 'plant', where: 'rect:0,0,9,9' }),
    rangeFail('am.1', 'rect:0,0,9,9', [[1, 1, 'Crystal'], [2, 1, 'Crystal']], { item: 'SeedB', step_item: 'SeedB' }),
    ge('am.1', 'farm:SeedB', 'blocked', { mode: 'plant', where: 'rect:0,0,9,9' }),
  ], [[1, 1], [2, 1]]);
  writeRawWM(ambigStore.dir, {
    version: 1, nextId: 10,
    id: [5], kind: [2], x: [1], y: [1], reason: [22], sub: ['SeedA'],
    groundN: [1], ground: [1, 1, 13], blocks: ['Crystal 땅'], words: [''],
    firstUnix: [1_800_000_000], lastUnix: [1_800_000_010], count: [1],
    released: [false], releasedUnix: [0], releasedBy: [''],
  });
  const ambigPlan = {
    decision: 'set',
    plan: [
      { do: 'farm', mode: 'plant', item: 'SeedB', where: 'rect:0,0,9,9', count: 2 },
      { do: 'farm', mode: 'plant', item: 'SeedA', where: 'rect:0,0,9,9', count: 2 },
    ],
  };
  const frAmbig = createFailRecheck({ logsDir: path.join(TMP, 'logs-wm-ambig') });
  await decide({ fr: frAmbig, ctx: { store: ambigStore, recvAt: 1_800_000_050_000 }, first: ambigPlan, reply: ambigPlan, deadlineMs: 1 });
  const ambigCarried = frAmbig.takeCarried('w0a/claude');
  const seedAGoal = { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'SeedA', where: 'rect:0,0,9,9', count: 2 } };
  const ambigNext = await decide({ fr: frAmbig, ctx: { store: ambigStore, recvAt: 1_800_000_060_000 }, first: seedAGoal, reply: seedAGoal,
    shown: collectShown({ world: 'w0a', member: 'claude', carriedRefs: ambigCarried.refs }) });
  ok(ambigCarried.text.includes('(1,1) (2,1)') && ambigCarried.text.includes('위 기록과 같은 칸 1칸')
    && !ambigCarried.refs.some((r) => r.wm) && ambigNext.turns.length === 1,
    'ambiguous back-reference (1 of 2 earlier tiles) emits no wm ref and next decision re-asks once', JSON.stringify({ ambigCarried, turns: ambigNext.turns.length }));

  const uniqStore = storeOf([
    gs('uq.1', 'farm:SeedB', { mode: 'plant', where: 'rect:0,0,9,9' }),
    rangeFail('uq.1', 'rect:0,0,9,9', [[1, 1, 'Crystal']], { item: 'SeedB', step_item: 'SeedB' }),
    ge('uq.1', 'farm:SeedB', 'blocked', { mode: 'plant', where: 'rect:0,0,9,9' }),
  ], [[1, 1]]);
  writeRawWM(uniqStore.dir, {
    version: 1, nextId: 10,
    id: [5], kind: [2], x: [1], y: [1], reason: [22], sub: ['SeedA'],
    groundN: [1], ground: [1, 1, 13], blocks: ['Crystal 땅'], words: [''],
    firstUnix: [1_800_000_000], lastUnix: [1_800_000_010], count: [1],
    released: [false], releasedUnix: [0], releasedBy: [''],
  });
  const frUniq = createFailRecheck({ logsDir: path.join(TMP, 'logs-wm-uniq') });
  await decide({ fr: frUniq, ctx: { store: uniqStore, recvAt: 1_800_000_050_000 }, first: ambigPlan, reply: ambigPlan, deadlineMs: 1 });
  const uniqCarried = frUniq.takeCarried('w0a/claude');
  const uniqNext = await decide({ fr: frUniq, ctx: { store: uniqStore, recvAt: 1_800_000_060_000 }, first: seedAGoal, reply: seedAGoal,
    shown: collectShown({ world: 'w0a', member: 'claude', carriedRefs: uniqCarried.refs }) });
  ok(uniqCarried.text.includes('위 기록과 같은 칸 1칸')
    && uniqCarried.refs.some((r) => r.wm?.id === 'wm:5') && uniqNext.turns.length === 0 && uniqNext.h?.log.not_asked === 'present',
    'unambiguous back-reference (1 of 1 earlier tile) keeps wm ref and suppresses duplicate re-ask', JSON.stringify({ uniqCarried, turns: uniqNext.turns.length }));

  // 13e. resultHostChain: attaches on blocked farm report via goal_facts v6 (in_timeline === true), ignores flat text without goal_facts and skips in_timeline === false
  const cStore = caseStore();
  const rPlan = resultHostChain({
    store: cStore,
    report: { wake: { trigger: 'goal_stalled' }, timeline: [{ kind: 'step_end', ago_s: 0, step: 'farm HeartBerrySeed rect:-7,-10,-5,-10 mode=plant', outcome: 'blocked', basis: '안 된 칸 (-6,-10)' }] },
    goalFacts: goalFacts({ last: { do: 'farm', item: 'HeartBerrySeed', mode: 'plant', where: 'rect:-7,-10,-5,-10', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: false, items: [] } }),
    nowSec: 1795868209 + 3 * 86400, hostName: '1',
  });
  const rSolo = resultHostChain({
    store: cStore,
    report: { wake: { trigger: 'goal_stalled' }, timeline: [{ kind: 'step_end', ago_s: 0, goal: '밭 가꾸기 · mode=plant · item=HeartBerrySeed · where=rect:-6,-10,-5,-10', outcome: 'blocked' }] },
    goalFacts: goalFacts({ last: { do: 'farm', item: 'HeartBerrySeed', mode: 'plant', where: 'rect:-6,-10,-5,-10', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: false, items: [] } }),
    nowSec: 1795868209 + 3 * 86400, hostName: '1',
  });
  const rDone = resultHostChain({
    store: cStore,
    report: { wake: { trigger: 'goal_done' }, timeline: [{ kind: 'step_end', ago_s: 0, step: 'farm HeartBerrySeed rect:-7,-10,-5,-10 mode=plant', outcome: 'completed' }] },
    goalFacts: goalFacts({ last: { do: 'farm', item: 'HeartBerrySeed', mode: 'plant', where: 'rect:-7,-10,-5,-10', outcome: 'completed', in_timeline: true, slot: -1, answer_report: 0, move_blocked: false, items: [] } }),
    nowSec: 1795868209 + 3 * 86400, hostName: '1',
  });
  const rNotInTimeline = resultHostChain({
    store: cStore,
    report: { wake: { trigger: 'periodic' }, timeline: [] },
    goalFacts: goalFacts({ last: { do: 'farm', item: 'HeartBerrySeed', mode: 'plant', where: 'rect:-7,-10,-5,-10', outcome: 'blocked', in_timeline: false, slot: -1, answer_report: 0, move_blocked: false, items: [] } }),
    nowSec: 1795868209 + 3 * 86400, hostName: '1',
  });
  const rNoFactsFlat = resultHostChain({
    store: cStore,
    report: { why_ended: '막힘(된 칸 0/6) · 방금 — 안 된 칸 (-6,-10)', last_ended: { text: 'farm HeartBerrySeed rect:-7,-10,-5,-10 mode=plant' } },
    nowSec: 1795868209 + 3 * 86400, hostName: '1',
  });
  // Transient tool failure with a host chain still attaches via resultHostChain (persistentOnly=false)
  const trChainStore = storeOf([
    gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }),
    rangeFail('s1.1', 'farm', [[0, 0, 'Crystal']], { why: '대상 1칸이 있으나 씨앗 부족', why_code: 'tool' }),
    ge('s1.1', 'farm:SeedA', 'blocked'),
    chat('@Claude 저쪽 밭에 심어'), order('@Claude 저쪽 밭에 심어', '따름', 5),
    planRes(5, 'farm SeedA 5 rect:5,5,6,6 mode=plant'),
    gs('s1.6', 'farm:SeedA', { mode: 'plant', where: 'rect:5,5,6,6' }),
    ge('s1.6', 'farm:SeedA', 'completed', { mode: 'plant', where: 'rect:5,5,6,6' }),
    gs('s1.9', 'gather:Wood'),
  ], fieldTiles);
  const rTrans = resultHostChain({
    store: trChainStore,
    report: { wake: { trigger: 'goal_stalled' }, timeline: [{ kind: 'step_end', ago_s: 0, step: 'farm SeedA farm mode=plant', outcome: 'blocked' }] },
    goalFacts: goalFacts({ last: { do: 'farm', item: 'SeedA', mode: 'plant', where: 'farm', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: false, items: [] } }),
    nowSec: 1_800_000_100, hostName: 'Lu',
  });
  ok(rPlan.includes('끝난 농사 막힘 결과와 이어진 호스트 말 사슬') && rPlan.includes('바로잡아 성공으로 이어진 말') && !rPlan.includes('[r:')
    && rSolo.includes('바로잡아 성공으로 이어진 말') && rDone === '' && rTrans.includes('바로잡아 성공으로 이어진 말'),
    'resultHostChain: attaches for blocked farm goal_facts v6 (plan, standalone, transient); empty for completed', [rPlan, rSolo, rTrans].join('\n---\n'));
  ok(rNotInTimeline === '' && rNoFactsFlat === '',
    'resultHostChain: stays empty when goal_facts.last.in_timeline === false or when only flat report text is given without goal_facts', JSON.stringify({ rNotInTimeline, rNoFactsFlat }));

  // 13f. when() matches clockRel and actText keeps full 60+ char reason without ellipsis truncation
  const nowS = new Date(2026, 11, 2, 12, 0, 0).getTime() / 1000;
  const longWhy = '아주 긴 농사 실패 이유 문장이 사십 글자를 훌쩍 넘어가더라도 말줄임표로 잘리지 않고 끝까지 그대로 출력되어야 한다';
  const longAct = actText({ ...actOf({ act: 'farm.hoe', item: '', res: 'fail', target: { type: 'tile', where: 'rect:0,0,1,1' }, state: { tileset: 'Dirt' }, why: longWhy }), tile: [1, 1] });
  ok(when(nowS - 30, nowS) === '방금' && when(nowS - 300, nowS) === '5분 전'
    && longWhy.length > 50 && longAct.includes(longWhy) && !longAct.includes('…') && longAct.includes('막힘'),
    'when() uses clockRel; actText keeps 60+ char reason untruncated with 막힘', longAct);

  // 13g. readWayMemory handles UTF-8 BOM-prefixed way-memory.json files saved by C# Encoding.UTF8
  const bomDir = fs.mkdtempSync(path.join(TMP, 'wm-bom-'));
  fs.writeFileSync(path.join(bomDir, 'way-memory.json'), '\uFEFF' + JSON.stringify({
    version: 1,
    id: [3, 4],
    kind: [2, 2],
    x: [-9, -8],
    y: [-36, -36],
    reason: [22, 22],
    sub: ['HeartBerrySeed', 'HeartBerrySeed'],
    groundN: [1, 1],
    ground: [-9, -36, 10, -8, -36, 10],
    seed: [5001, 5001],
    blocks: ['Crystal', 'Crystal'],
    words: ['땅 불일치', '땅 불일치'],
    lastUnix: [1796544000, 1796544000],
    released: [true, false],
    releasedBy: ['ground', ''],
  }), 'utf8');
  const bomRows = readWayMemory(bomDir);
  ok(Array.isArray(bomRows) && bomRows.length === 2
    && bomRows[0].released === true && bomRows[0].releasedBy === 'ground' && bomRows[0].tiles[0][2] === 'Crystal'
    && bomRows[1].released === false && bomRows[1].tiles[0][0] === -8,
    'readWayMemory parses UTF-8 BOM-prefixed way-memory.json', bomRows);
}

console.log('14. #12 cutMore overflow resolution, actText no-duplicate tail, and tile_fails vs structured fail_refs');
{
  // 14a. 25-tile GroundMismatch (21 listed + cutMore=4): all resolved in way-memory.json -> stale=true, unknownMore=0, failGroups=[]
  const cutTiles21 = [];
  const allPlots = [];
  for (let i = 0; i < 25; i++) {
    allPlots.push({ x: i, y: 0 });
    if (i < 21) cutTiles21.push([i, 0, 'Crystal']);
  }
  const plots = plotSet(allPlots);
  const fRow = {
    kind: 'act', run: 's1.1', t: 1000,
    d: {
      v: 1, act: 'farm.plant', key: 'farm:HeartBerrySeed', item: 'HeartBerrySeed', step_item: 'HeartBerrySeed', res: 'fail',
      target: { type: 'area', name: '공용 밭', where: 'farm' }, tile: [0, 0],
      state: { cut: { Crystal: 25 }, cut_tiles: cutTiles21, cut_more: 4, seed_grounds: ['Dirt'] },
      why: '땅이 씨앗과 안 맞음(빈 칸 25)', why_code: '0',
    },
  };
  const st = storeOf([
    { ...gs('s1.1', 'farm:HeartBerrySeed', { mode: 'plant', where: 'farm' }), t: 999 },
    fRow,
    { ...ge('s1.1', 'farm:HeartBerrySeed', 'blocked', { mode: 'plant', where: 'farm' }), t: 1001 },
  ]);
  const stp = { i: 0, do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' };

  const wmAllReleased = [];
  for (let i = 0; i < 25; i++) {
    wmAllReleased.push({ id: i + 1, reason: 22, sub: 'HeartBerrySeed', tiles: [[i, 0, 'Crystal']], firstUnix: 1000, lastUnix: 1000, count: 1, blocks: 'Crystal', words: '땅 불일치', released: true, releasedUnix: 1050, releasedBy: 'ground' });
  }
  const gAllCleared = failGroups(st, [stp], { plots, wayMem: wmAllReleased });
  ok(gAllCleared.length === 0, '#12 all 25 tiles resolved in way-memory.json -> 0 failGroups (no repeated re-ask)', gAllCleared);

  // 14b. 21 listed resolved, 1 of the 4 overflow tiles still live -> unknownMore === 1 and groupLine reports 1칸 (not 4칸)
  const wmOneLeft = wmAllReleased.map((r, i) => (i === 23 ? { ...r, released: false, releasedUnix: 0, releasedBy: '' } : r));
  const gOneLeft = failGroups(st, [stp], { plots, wayMem: wmOneLeft });
  const txtOne = gOneLeft.length ? factsText(gOneLeft, { store: st, nowSec: 1100, hostName: 'H' }) : '';
  ok(gOneLeft.length >= 1 && gOneLeft[0].fails[0].unknownMore === 1 && txtOne.includes('뺀 칸 1칸') && !txtOne.includes('뺀 칸 4칸'),
    '#12 1 overflow tile live -> unknownMore=1 and groupLine shows 1칸 instead of cutMore=4', txtOne);

  // 14c. Later order's live row (firstUnix > f.t + 2), earlier order's untouched row (lastUnix < f.t - 2), different seed, NoStand -> NOT counted as f's unknownMore
  const wmOtherOrders = [
    ...wmAllReleased,
    { id: 100, reason: 22, sub: 'HeartBerrySeed', tiles: [[22, 0, 'Crystal']], firstUnix: 1200, lastUnix: 1200, count: 1, blocks: 'Crystal', words: '땅 불일치', released: false, releasedUnix: 0, releasedBy: '' },
    { id: 101, reason: 22, sub: 'HeartBerrySeed', tiles: [[24, 0, 'Crystal']], firstUnix: 700, lastUnix: 700, count: 1, blocks: 'Crystal', words: '땅 불일치', released: false, releasedUnix: 0, releasedBy: '' },
    { id: 102, reason: 22, sub: 'BombPepperSeed', tiles: [[21, 0, 'Crystal']], firstUnix: 1000, lastUnix: 1000, count: 1, blocks: 'Crystal', words: '땅 불일치', released: false, releasedUnix: 0, releasedBy: '' },
    { id: 103, reason: 23, sub: '', tiles: [[23, 0, '']], firstUnix: 1000, lastUnix: 1000, count: 1, blocks: '옆에 설 칸 없음', words: '설 칸 없음', released: false, releasedUnix: 0, releasedBy: '' },
  ];
  const rec = records(st);
  const fPos = rec.rows.findIndex((r) => r.kind === 'act');
  const staleOther = staleOf(rec, rec.rows[fPos], fPos, wmOtherOrders, plots);
  ok(staleOther.unknownMore === 0 && staleOther.stale === true,
    '#12 other order / different seed / NoStand rows excluded from unknownMore', staleOther);

  // 14d. plots == null -> conservative fallback retains cutMore (4)
  const staleNoPlots = staleOf(rec, rec.rows[fPos], fPos, wmAllReleased, null);
  ok(staleNoPlots.unknownMore === 4 && staleNoPlots.stale === false,
    '#12 missing farm plots ledger conservatively keeps cutMore=4', staleNoPlots);

  // 14e. actText preserves parenthesized detail without duplicating coord/ground already present in why
  const dupTile = { ...actOf({ act: 'farm.plant', item: 'HeartBerrySeed', res: 'fail', target: { type: 'tile', where: 'tile:3,4' }, state: { tileset: 'Crystal' }, why: '(3,4) Crystal 땅 — 심지 못함(빈 칸 0)' }), tile: [3, 4] };
  const dupLine = actText(dupTile);
  ok(dupLine.includes('(빈 칸 0)') && !dupLine.includes('· 칸 (3,4)') && dupLine.split('Crystal').length === 2,
    '#12 actText preserves (...) detail and avoids duplicate coord/ground tail', dupLine);

  // 14f. FarmField cross-pin: tile_fails alone carries no fail_refs (re-asks); goal_facts.shown_fail_refs suppresses matching group only
  const csharpFarmField = '"farm":{"plots":4,"in_view":4,"empty":2,"growing":0,"dry":0,"ripe":0,"next_ripe_s":-1,"seeds":"없음","seeds_in_chests":0,"hoe":"None","water_can":"None","water_known":0,"tile_fails":"(12,-8) 씨앗 심기 HeartBerrySeed — 땅이 씨앗과 안 맞음(Crystal 땅, 1회, 2분 전); (13,-8) 씨앗 심기 — 옆에 설 칸 없음(1회, 2분 전)"}';
  const csharpReport = JSON.parse(`{"wake":{"trigger":"periodic"},"timeline":[],"state":{"world":{${csharpFarmField}}}}`);
  const gmGroup = { fails: [{ row: { id: 501, act: 'farm.plant', item: 'HeartBerrySeed', target: { type: 'area', where: 'farm' }, why: '땅이 씨앗과 안 맞음(Crystal)' }, live: [[12, -8, 'Crystal']] }] };
  const nsGroup = { fails: [{ row: { id: 502, act: 'farm.plant', item: '', target: { type: 'tile', where: 'tile:13,-8' }, why: '옆에 설 칸 없음', state: {} }, live: [[13, -8, '']] }] };
  const tileFailsBody = {
    report_id: 1, goal_rev: 1,
    report: csharpReport,
    goal_facts: goalFacts({ shown_fail_refs: [] }),
    events_facts: eventsFacts(),
  };
  const aTileFails = assemble({ body: tileFailsBody, brief: '' }, { side: readSideBundle(tileFailsBody, tileFailsBody.report) });
  const shownTileFails = collectShown({ world: 'w0a', member: 'claude', reportRefs: aTileFails.failRefs });
  const detailedEventBody = {
    report_id: 2, goal_rev: 1,
    report: { ...tileFailsBody.report, timeline: [{ kind: 'step_end', ago_s: 0, basis: '(13,-8) 옆에 설 칸 없음' }] },
    goal_facts: goalFacts({ shown_fail_refs: [{ id: 502 }] }),
    events_facts: eventsFacts(),
  };
  const aDetailed = assemble({ body: detailedEventBody, brief: '' }, { side: readSideBundle(detailedEventBody, detailedEventBody.report) });
  const shownDetailed = collectShown({ world: 'w0a', member: 'claude', reportRefs: aDetailed.failRefs });
  ok(aTileFails.failRefs.length === 0 && !isGroupShown(shownTileFails, gmGroup) && !isGroupShown(shownTileFails, nsGroup)
    && isGroupShown(shownDetailed, nsGroup) && !isGroupShown(shownDetailed, gmGroup),
    'tile_fails alone emits no fail_refs (negative), while goal_facts.shown_fail_refs suppresses matching group only',
    JSON.stringify({ tileFails: aTileFails.failRefs, detailed: aDetailed.failRefs }));
}

{
  const A = 'station:Furnace@3,-7', B = 'station:Furnace@4,-7', pot = 'pot:CookingPot@3,-7';
  const put = { do: 'smelt', mode: 'put', item: 'CopperBar', where: A, count: 1 }, take = { ...put, mode: 'take' };
  const cook = { do: 'cook', mode: 'put', item: 'HeartBerry', second: 'BombPepper', where: pot, count: 1 };
  const craft = { do: 'craft', item: 'Torch', where: 'station:Bench@3,-7', count: 1 };
  const why = '시설 접근: 아는 길 없음', live = new Set(['42,3,-7']);
  const okAt = (where, ok = 1) => ({ act: 'smelt.take', item: 'IronBar', where, ok, tiles: [[3, -7]] });
  const failed = (s = put, run = 'r', patch = {}) => {
    const key = s.do + ':' + s.item;
    return [gs(run, key), { kind: 'act', run, d: { v: 1, act: s.mode ? s.do + '.' + s.mode : s.do, key, item: s.item,
      step_item: s.item, second: s.second, res: 'fail', target: { type: s.where.split(':')[0], name: s.where.split(':')[1].split('@')[0], where: s.where },
      tile: [3, -7], state: { way_id: 42, way_at: [3, -7] }, why, why_code: 'approach_no_path', ...patch } },
      ge(run, key, 'blocked', { kind: s.do, acts: [] })];
  };
  const match = (events, goal = put, noPathLive = live) => failGroups(storeOf(events), answerSteps({ goal }), { noPathLive });
  const pick = (store, goal, opts = {}) => decide({ ctx: { store }, first: { decision: 'set', goal },
    reply: { decision: 'set', goal }, noPathLive: live, ...opts });
  for (const [name, id, count] of [['restored or reused on the same tile', '42,3,-7', 1], ['reused elsewhere', '42,4,-7', 0],
    ['new id', '43,3,-7', 0]]) {
    const a = await pick(storeOf(failed()), put, { noPathLive: new Set([id]) });
    ok(a.turns.length === count && (!count || a.h.log.kept_place), 'NoPath ' + name);
  }
  for (const state of [{}, { way_id: 42 }, { way_id: '42', way_at: [3, -7] }, { way_id: 42, way_at: ['3', -7] }])
    ok(!match(failed(put, 'r', { state })).length, 'missing or invalid evidence ' + JSON.stringify(state));
  ok(!match(failed().slice(0, 2)).length && !match(failed(put, 'r', { why_code: 'approach' })).length &&
    !match(failed(), put, null).length && !match(failed(), put, new Set()).length, 'open, ordinary access, unknown or released');
  for (const badWhy of ['', ' \t\r\n', '\x00\x1f'])
    ok(!match(failed(put, 'r', { why: badWhy })).length, 'empty facility cause excluded ' + JSON.stringify(badWhy));
  for (const field of ['do', 'mode', 'where', 'item', 'second']) {
    const malformed = { ...cook, [field]: [cook[field]] };
    ok(!(await pick(storeOf(failed(cook)), malformed)).turns.length, 'array in facility ' + field + ' cannot trigger a call');
  }
  ok(!match(failed(craft), { ...craft, mode: [] }).length, 'craft mode is absent or a string');
  const success = a => ge('later', 'smelt:IronBar', 'completed', { acts: [a] });
  for (const [a, expected] of [[okAt(A), 0], [okAt(B), 1], [okAt(A, '1'), 1], [okAt(A, 0), 1], [{ ...okAt(A), ok: undefined }, 1]])
    ok(match([...failed(), success(a)].map(e => ({ ...e, t: 100 }))).length === expected, 'later closed success ' + JSON.stringify(a));
  const own = failed(); own[2].d.acts.push(okAt(A));
  ok(match([success(okAt(A)), ...own, gs('open', 'smelt:IronBar')]).length === 1, 'earlier, own and open run do not release');
  ok(!match([...failed(cook), success({ ...okAt(pot), act: 'cook.fill' })], cook).length, 'another action at same pot releases');
  for (const goal of [take, { ...put, where: B }, { ...put, item: 'IronBar' }, { ...put, where: '' }, { ...put, where: 'station:Other@3,-7' },
    { ...craft, where: 'hand' }, { ...cook, mode: 'wait' }, { ...cook, second: '' }, { ...cook, item: cook.second, second: cook.item }])
    ok(!match([...failed(), ...failed(cook, 'c'), ...failed(craft, 'b')], goal).length, 'different or implicit ' + JSON.stringify(goal));
  for (const s of [cook, { ...cook, second: cook.item }, { ...cook, mode: 'fill', second: undefined }, { ...cook, mode: 'take', second: undefined }, craft])
    ok(match(failed(s), s).length === 1, 'same explicit ' + JSON.stringify(s));
  const store = storeOf([...failed(), ...failed(take, 't'), ...failed(cook, 'c'), ...failed(craft, 'b')]);
  const many = await pick(store, put, { first: { decision: 'set', plan: [put, put, cook, craft, take] } });
  ok(many.turns.length === 1 && many.h.log.asked_groups.length === 3 && many.h.log.asked_groups[0] === 'smelt.put|CopperBar||' + A &&
    many.h.facts.includes('요리 put HeartBerry + BombPepper(' + pot + ')') && many.h.facts.includes('제작 만들기 Torch'), 'one ordered block, deduplicated and capped');
  const putId = store.rows().find(r => r.kind === 'act' && r.act === 'smelt.put')?.id;
  const takeId = store.rows().find(r => r.kind === 'act' && r.act === 'smelt.take')?.id;
  const cookId = store.rows().find(r => r.kind === 'act' && r.act === 'cook.put')?.id;
  const craftId = store.rows().find(r => r.kind === 'act' && r.act === 'craft')?.id;
  for (const [first, next, count] of [[put, put, 0], [put, take, 1], [cook, cook, 0]]) {
    const a = await pick(store, first, { deadlineMs: 1 });
    const c = a.fr.takeCarried('w0a/claude');
    const bTextOnly = await pick(store, { ...next, count: 5 }, { baseTurn: c.text });
    const b = await pick(store, { ...next, count: 5 }, { baseTurn: c.text, shown: collectShown({ world: 'w0a', member: 'claude', carriedRefs: c.refs }) });
    ok(!a.turns.length && a.h.log.not_asked === 'no_time' && a.h.log.asked_groups.length && c.text && c.refs.length === 1 && !a.fr.takeCarried('w0a/claude').text &&
      bTextOnly.turns.length === 1 && b.turns.length === count && (count || b.h.log.not_asked === 'present'),
      'carry once with structured refs (text-only negative, ref-backed positive) ' + first.do + next.mode);
  }
  const splitWhy = '가공 시설 접근\r\n\t\x00\x1f아는 길 없음';
  const splitStore = storeOf(failed(put, 'r', { why: splitWhy }));
  const deferred = await pick(splitStore, put, { deadlineMs: 1 });
  const carried = deferred.fr.takeCarried('w0a/claude');
  const again = await pick(splitStore, put, { baseTurn: carried.text, shown: collectShown({ world: 'w0a', member: 'claude', carriedRefs: carried.refs }) });
  ok(carried.text.includes('"가공 시설 접근 아는 길 없음"') && !again.turns.length && again.h?.log.not_asked === 'present',
    'one-line facility reason survives carry with structured ref without another call');
  for (const [goal, title, actId] of [
    [put, `자동 가공 넣기 — ${A}에 CopperBar 1개분 재료 넣기`, putId],
    [take, `자동 가공 꺼내기 — ${A}에서 CopperBar 2개 꺼내기`, takeId],
    [cook, `요리하기(솥에 재료 넣기·다 된 요리 꺼내기) · mode=put · item=HeartBerry · second=BombPepper · where=${pot}`, cookId],
    [craft, `횃불(Torch) 3개 만들기 · where=${craft.where}`, craftId],
  ]) {
    const rep = { wake: { trigger: 'goal_stalled' }, timeline: [{ kind: 'step_end', ago_s: 0, goal: title, outcome: 'blocked', basis: why }] };
    const textOnly = await pick(store, goal, { baseTurn: JSON.stringify(rep) });
    const body = { report_id: 1, goal_rev: 1, report: rep,
      goal_facts: goalFacts({ last: { do: goal.do, item: goal.item, mode: goal.mode || '', where: goal.where || '', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: false, items: [] }, shown_fail_refs: [{ id: actId }] }) };
    const assembled = assemble({ body, brief: '' }, { side: readSideBundle(body, body.report) });
    const withRef = await pick(store, goal, { shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: assembled.failRefs }) });
    ok(textOnly.turns.length === 1 && withRef.h?.log.not_asked === 'present' && !withRef.turns.length, 'Korean goal text-only negative, goal_facts.shown_fail_refs positive ' + title);
  }
  // T12 / Q1: live NoPath (actId=2) followed by ordinary approach (actId=5) across 4-zone report forms
  const stopped = { at: `smelt CopperBar 2 ${A} mode=put`, why: '붙잡힘' };
  const retryWhy = '선택한 시설로 가지 못함 이 목적지까지 길 없음 판정이 아직 유효함.';
  const retry = storeOf([...failed(), ...failed(put, 'retry', { why_code: 'approach', why: '선택한 시설로 가지 못함', state: {} })]);
  const liveNoPathId = retry.rows().find(r => r.kind === 'act' && r.whyCode === 'approach_no_path').id;
  const ordApproachId = retry.rows().find(r => r.kind === 'act' && r.whyCode === 'approach').id;
  for (const [label, body] of [
    ['step_end', { report: { wake: { trigger: 'goal_stalled' }, timeline: [{ kind: 'step_end', ago_s: 0, step: stopped.at, outcome: 'blocked', basis: retryWhy }] },
      goal_facts: goalFacts({ last: { do: 'smelt', item: 'CopperBar', mode: 'put', where: A, outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: true, items: [] }, shown_fail_refs: [{ id: liveNoPathId }] }) }],
    ['stopped with step_end', { report: { wake: { trigger: 'goal_stalled' }, timeline: [{ kind: 'step_end', ago_s: 0, step: stopped.at, outcome: 'blocked', basis: retryWhy }], state: { work: { plan: { stopped } } } },
      goal_facts: goalFacts({ last: { do: 'smelt', item: 'CopperBar', mode: 'put', where: A, outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: true, items: [] },
        stopped: { at_do: 'smelt', at_item: 'CopperBar', answer_report: 0, move_blocked: true, items: [] }, shown_fail_refs: [{ id: liveNoPathId }] }) }],
    ['stopped inline carry', { report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: { plan: { stopped: { at: stopped.at, why: '붙잡힘 — ' + retryWhy } } } } },
      goal_facts: goalFacts({ stopped: { at_do: 'smelt', at_item: 'CopperBar', answer_report: 0, move_blocked: true, items: [] }, shown_fail_refs: [{ id: liveNoPathId }] }) }],
  ]) {
    const aWithLive = assemble({ body: { report_id: 1, goal_rev: 1, ...body }, brief: '' }, { side: readSideBundle(body, body.report) });
    const pos = await pick(retry, put, { shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: aWithLive.failRefs }) });
    const negOnlyOrd = await pick(retry, put, { shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: [{ id: ordApproachId }] }) });
    const negNoRef = await pick(retry, put, { baseTurn: JSON.stringify(body.report) });
    ok(!pos.turns.length && pos.h?.log.not_asked === 'present' && negOnlyOrd.turns.length === 1 && negNoRef.turns.length === 1,
      `T12/Q1 ${label}: live NoPath ref suppresses, ordinary approach ref or no ref re-asks`);
  }
  // Empty/invalid goal_facts.shown_fail_refs re-asks across selection-ok, selection-off, and selection-error paths
  const realSel = createSelector({ game: null, briefRaw: briefRawOf(), cfg: {}, logsDir: null });
  const emptyRefCases = [
    ['empty shown_fail_refs', { wake: { trigger: 'periodic' }, timeline: [{ kind: 'step_end', ago_s: 0, step: stopped.at, outcome: 'blocked', basis: retryWhy }], state: { work: { plan: { stopped } } } },
      { goal_facts: goalFacts({ last: { do: 'smelt', item: 'CopperBar', mode: 'put', where: A, outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: true, items: [] }, shown_fail_refs: [] }) }],
    ['legacy v5 goal_facts ignored', { wake: { trigger: 'periodic' }, timeline: [{ kind: 'step_end', ago_s: 0, step: stopped.at, outcome: 'blocked', basis: retryWhy }] },
      { goal_facts: { v: 5, now: null, last: { do: 'smelt', item: 'CopperBar', mode: 'put', slot: -1, answer_report: 0, ptr_pre: '', ptr_post: '', move_blocked: true, items: [], fail_refs: [{ id: liveNoPathId }] }, stopped: null, plan_now: null, recent_first: null, last_decision: null, plan: [], latest_order_id: 0, orders: [] } }],
  ];
  for (const [label, fullRep, sideRaw] of emptyRefCases) {
    const validSide = readSideBundle(sideRaw, fullRep);
    const throwSel = { on: () => true, select: () => { throw new Error('sel boom'); } };
    const aSel = assemble({ selector: realSel, body: { report_id: 1, goal_rev: 1, report: fullRep }, brief: '' }, { report: fullRep, name: 'Claude', side: validSide });
    const aOff = assemble({ selector: null, body: { report_id: 1, goal_rev: 1, report: fullRep }, brief: '' }, { report: fullRep, name: 'Claude', side: validSide });
    const aErr = assemble({ selector: throwSel, body: { report_id: 1, goal_rev: 1, report: fullRep }, brief: '' }, { report: fullRep, name: 'Claude', side: validSide });
    const pSel = await pick(retry, put, { shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: aSel.failRefs }) });
    const pOff = await pick(retry, put, { shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: aOff.failRefs }) });
    const pErr = await pick(retry, put, { shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: aErr.failRefs }) });
    ok(aSel.failRefs.length === 0 && aOff.failRefs.length === 0 && aErr.failRefs.length === 0
      && pSel.turns.length === 1 && pOff.turns.length === 1 && pErr.turns.length === 1,
      `missing/empty shown_fail_refs (${label}) re-asks once on selection-ok, selection-off, and selection-error paths`,
      JSON.stringify({ sel: aSel.failRefs, off: aOff.failRefs, err: aErr.failRefs }));
  }
  // Old NoPath ID with identical cause does not hide newer NoPath ID
  const twoNoPaths = storeOf([...failed(put, 'r1'), ...failed(put, 'r2')]);
  const [oldFacId, newFacId] = twoNoPaths.rows().filter(r => r.kind === 'act').map(r => r.id);
  const oldOnly = await pick(twoNoPaths, put, { shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: [{ id: oldFacId }] }) });
  const newShown = await pick(twoNoPaths, put, { shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: [{ id: newFacId }] }) });
  ok(oldOnly.turns.length === 1 && newShown.turns.length === 0 && newShown.h?.log.not_asked === 'present',
    'older facility act ID with same reason does not hide newer facility act ID');
  // Query rendering exposure: intact smelt.put line -> exposed, truncated line -> dropped, cook.put -> excluded (hidden second),
  // and quoted-duplicate line after original failure is dropped -> NOT exposed (no text endsWith fallback)
  const qCtx = contextOf(store, { world: 'w0a', member: 'claude', tile: [3, -7] });
  const qPut = runQueries(qCtx, [{ q: 'follow', id: `e:${putId}` }]);
  const qCook = runQueries(qCtx, [{ q: 'follow', id: `e:${cookId}` }]);
  const putLine = qPut.text.split('\n').find(l => l.startsWith(`[e:${putId}]`));
  const longStore = storeOf(failed(put, 'rlong', { why: why + ' · ' + '막힌 사유 상세 '.repeat(35) }));
  const longPutId = longStore.rows().find(r => r.kind === 'act' && r.act === 'smelt.put')?.id;
  const longCtx = contextOf(longStore, { world: 'w0a', member: 'claude', tile: [3, -7] });
  const cutFront = createFront({ readKey: false, env: { MEM_FRONT: '1', MEM_FRONT_NEW: '1', MEM_FRONT_GATE_N: '1', MEM_FRONT_ENTRY_MAX: '300' },
    gate: async () => ({ ok: true, pPast: 1, pGame: 0, ms: 1 }),
    call: async () => ({ ok: true, ms: 1, text: JSON.stringify({ recall: [{ q: 'follow', id: `e:${longPutId}` }] }) }) });
  const fCutRep = { wake: { trigger: 'host_said' }, timeline: [], state: { work: { host_orders: [{ id: 1, text: '@Claude 확인', ago_s: 1, state: '받음', active: true }] } } };
  const fCut = await cutFront.run({ member: 'claude', world: 'w0a', name: 'Claude', reportId: 1, report: fCutRep, ctx: longCtx, goalFacts: goalFacts({ latest_order_id: 1, orders: [{ id: 1, state: '받음', text: '@Claude 확인', is_cmd: false, ago_s: 1, unix: 1, goal: null }] }) });
  // Store where real failure row is older and dropped by capEntries (COUNT_N.when=1), while newer chat row ends with exact failure line text
  const quoteEvents = [
    ...failed(put, 'rq'),
    { id: 900, world: 'w0a', char: 'claude', sess: 's1', run: '', t: 1_800_000_050, play: 500, src: 'host', kind: 'chat',
      d: { from: 'Luminous', role: 'host', text: putLine, to: ['Claude'], tile: [3, -7] } },
  ];
  const quoteStore = storeOf(quoteEvents);
  const quoteCtx = contextOf(quoteStore, { world: 'w0a', member: 'claude', tile: [3, -7] });
  const quoteFront = createFront({ readKey: false, env: { MEM_FRONT: '1', MEM_FRONT_NEW: '1', MEM_FRONT_GATE_N: '1', MEM_FRONT_N: 'when:1' },
    gate: async () => ({ ok: true, pPast: 1, pGame: 0, ms: 1 }),
    call: async () => ({ ok: true, ms: 1, text: JSON.stringify({ recall: [{ q: 'when', play: [0, 1000], kind: 'act|chat' }] }) }) });
  const fQuote = await quoteFront.run({ member: 'claude', world: 'w0a', name: 'Claude', reportId: 2, report: fCutRep, ctx: quoteCtx, goalFacts: goalFacts({ latest_order_id: 1, orders: [{ id: 1, state: '받음', text: '@Claude 확인', is_cmd: false, ago_s: 1, unix: 1, goal: null }] }) });
  ok(qPut.failRefs.some(r => r.id === putId) && fCut.block.includes('이 항목') && fCut.failRefs.length === 0 && qCook.failRefs.length === 0
    && fQuote.block.includes(putLine) && !fQuote.block.includes(`\n${putLine}`) && fQuote.failRefs.length === 0,
    'memquery/front failRefs: intact smelt.put exposed, capEntry-truncated dropped, cook.put excluded, quoted-duplicate after drop NOT exposed',
    JSON.stringify({ qPut: qPut.failRefs, fCut: fCut.failRefs, fQuote: fQuote.failRefs }));
  ok((await pick(store, put, { shown: collectShown({ world: 'w0a', member: 'claude', frontRefs: qPut.failRefs }) })).turns.length === 0
    && (await pick(longStore, put, { shown: collectShown({ world: 'w0a', member: 'claude', frontRefs: fCut.failRefs }) })).turns.length === 1
    && (await pick(quoteStore, put, { shown: collectShown({ world: 'w0a', member: 'claude', frontRefs: fQuote.failRefs }) })).turns.length === 1
    && (await pick(store, cook, { shown: collectShown({ world: 'w0a', member: 'claude', frontRefs: qCook.failRefs }) })).turns.length === 1,
    'fail-recheck exposure obeys structural failRefs (smelt.put positive, truncated, quoted-duplicate, & cook.put negative)');
  const other = 'pot:CookingPot@6,-7', key = 'cook:HeartBerry';
  const correction = [chat('옆 솥'), order('옆 솥', '따름', 3), gs('fix', key, { source: 'llm:claude#3' }),
    planRes(3, `cook HeartBerry 1 ${other} mode=put second=BombPepper`),
    ge('fix', key, 'completed', { acts: [{ act: 'cook.put', where: other, item: cook.item, ok: 1 }] })];
  const chain = events => match([...failed(cook), ...events], cook)[0];
  const continued = structuredClone(correction);
  continued[2].kind = 'goal_continue';
  continued[4].d.resets = 1;
  continued.unshift(gs('fix', key, { source: 'llm:claude#2' }), planRes(2, `cook HeartBerry 1 ${pot} mode=fill`));
  ok(chain(continued).chain.fixed, 'completed continuation with earlier segment on another pot');
  continued[1].d.goal = correction[3].d.goal;
  ok(!chain(continued).chain.fixed, 'mixed total cannot be credited to a correction');
  const good = chain(correction);
  ok(good.chain.fixed && factsText([good], { store: storeOf(correction) }).includes('mode=put second=BombPepper'), 'accepted correction includes second, start before acceptance');
  const refused = structuredClone(correction);
  refused[3].d.decision = 'set-refused';
  const denied = chain(refused).chain;
  ok(!denied.fixed && !denied.open.length, 'accepted set-refused has no host link');
  const ambiguous = structuredClone(correction);
  ambiguous[3].d.goal = correction[3].d.goal.replace('BombPepper', 'Carrock') + ' → ' + correction[3].d.goal;
  const uncertain = chain(ambiguous).chain;
  ok(!uncertain.fixed && !uncertain.doneElse && uncertain.open.length === 1, 'same pot and first ingredient cannot identify the executed pair');
  const distinct = structuredClone(correction);
  distinct[3].d.goal = `cook HeartBerry 1 ${other} mode=fill → ` + distinct[3].d.goal;
  ok(chain(distinct).chain.fixed, 'the action uniquely identifies the corrected step');
  const elsewhere = chain(correction.slice(2)).chain;
  ok(!elsewhere.fixed && elsewhere.doneElse?.where === other, 'unambiguous pair still identifies work done elsewhere');
  for (const change of [e => e[2].d.source = 'llm:claude#4', e => e[4].d.acts = [],
    e => e.splice(4, 0, { ...e[2], kind: 'goal_continue' }), e => e[1].sess = 's2']) {
    const e = structuredClone(correction); change(e);
    ok(!chain(e).chain.fixed, 'no unsupported correction ' + change);
  }
  const farm = [0, 1, 2].flatMap(x => [gs('f' + x, 'farm:SeedA'), rangeFail('f' + x, 'tile:' + x + ',0', [[x, 0, 'Dirt']]), ge('f' + x, 'farm:SeedA', 'blocked')]);
  const mixed = storeOf([...farm, ...failed()], [[0,0],[1,0],[2,0]]);
  const seed = { do: 'farm', mode: 'plant', item: 'SeedA', where: 'farm' };
  const first = { decision: 'set', plan: [put, seed, { ...seed, where: 'tile:0,0' }] };
  const x = await pick(mixed, put, { first });
  const farmIds = mixed.rows().filter(r => r.kind === 'act' && r.act === 'farm.plant').map(r => ({ id: r.id }));
  const y = await pick(mixed, put, { first, shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: farmIds }) });
  ok(x.h.log.asked_groups.length === 3 && x.h.log.asked_groups.every(k => k.startsWith('farm.')) &&
    y.h?.log.present === 3 && y.h.log.asked_groups.length === 1 && y.h.log.asked_groups[0].startsWith('smelt.'), 'farm priority and visible slots');
  // Decision ① (M-1): farm per-step cap (2) applies AFTER seen: when top 2 of 3 farm groups are seen, 3rd unseen group fills slot
  const farm3 = [0, 1, 2].flatMap(k => [gs('fs' + k, 'farm:SeedA'), rangeFail('fs' + k, 'tile:' + k + ',0', [[k, 0, 'Crystal']]), ge('fs' + k, 'farm:SeedA', 'blocked')]);
  const st3 = storeOf(farm3, [[0, 0], [1, 0], [2, 0]]);
  const top2Ids = st3.rows().filter(r => r.kind === 'act').slice(-2).map(r => ({ id: r.id }));
  const seen2 = await pick(st3, seed, { first: { decision: 'set', goal: seed }, noPathLive: null,
    shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: top2Ids }) });
  ok(seen2.h?.log.present === 2 && seen2.h.log.asked_groups.length === 1 && seen2.h.log.asked_groups[0] === 'farm.plant|SeedA|tile:0,0' && seen2.turns.length === 1,
    'farm per-step cap (2) runs after seen: 3rd unseen farm group fills slot when top 2 are seen');
}

console.log('12. named chest (store/take) and maintenance (repair/upgrade/salvage) access failure expansion (2-A)');
{
  const C1 = 'chest:42,10', C1Named = 'chest:InventoryChest@42,10', C1Plus = 'chest:+042,010', C2 = 'chest:10,20';
  const M1 = 'station:SalvageAndRepairStation@-7,-3', M2 = 'station:SalvageAndRepairStation@5,5', U1 = 'station:UpgradeForge@3,4';
  const cWhy = '지목 상자 접근: 아는 길 없음 — 지목 상자 (42,10)까지 길 못 찾음';
  const mWhy = '정비 시설 접근: 아는 길 없음 — station:SalvageAndRepairStation@-7,-3까지 길 못 찾음';
  const live = new Set(['51,42,10', '63,-7,-3', '64,3,4']);

  const chestFail = (run = 'c1', { act = 'take', item = 'CopperOre', where = C1, tile = [42, 10], way_id = 51, why_code = 'approach_no_path', why = cWhy, state, open = false } = {}) => [
    gs(run, act + (item ? ':' + item : ''), { source: 'llm:claude#1' }),
    { kind: 'act', run, d: { v: 1, act, key: act + (item ? ':' + item : ''), item, step_item: item, res: 'fail',
      target: { type: 'chest', name: 'chest', where }, tile, why_code, why,
      state: state ?? (way_id ? { way_id, way_at: tile } : {}) } },
    ...(open ? [] : [ge(run, act + (item ? ':' + item : ''), 'blocked', { acts: [{ act, item, where, ok: 0, fail: 1 }] })]),
  ];
  const maintFail = (run = 'm1', { act = 'maintain.repair', item = '', where = M1, tile = [-7, -3], way_id = 63, why_code = 'approach_no_path', why = mWhy, state, open = false } = {}) => [
    gs(run, 'maintain', { source: 'llm:claude#1' }),
    { kind: 'act', run, d: { v: 1, act, key: 'maintain', item, step_item: item, res: 'fail',
      target: { type: 'station', name: where.slice(8, where.indexOf('@')), where }, tile, why_code, why,
      state: state ?? (way_id ? { way_id, way_at: tile } : {}) } },
    ...(open ? [] : [ge(run, 'maintain', 'blocked', { acts: [{ act, item, where, ok: 0, fail: 1 }] })]),
  ];

  const runPick = (store, goal, { first = { decision: 'set', goal }, baseTurn = 'report', shown = null, deadlineMs = 60000, noPathLive = live, reply = first } = {}) =>
    decide({ ctx: { store }, first, reply, baseTurn, shown, deadlineMs, noPathLive });

  // (1) Chest 2-A place matching & normalization + non-named exclusions
  const cStore = storeOf(chestFail());
  for (const goal of [
    { do: 'store', where: C1 },
    { do: 'store', item: 'Wood', where: C1Named },
    { do: 'store', item: 'Wood', where: C1Plus },
    { do: 'take', item: 'TinOre', count: 5, where: C1 },
  ]) {
    const r = await runPick(cStore, goal);
    ok(r.turns.length === 1 && r.h.log.asked_groups[0] === 'chest|' + C1, 'chest 2-A matches ' + JSON.stringify(goal));
  }
  for (const goal of [
    { do: 'store' },
    { do: 'store', item: 'Wood', where: 'base' },
    { do: 'store', item: 'Wood', where: 'base:main' },
    { do: 'store', item: 'Wood', where: 'base:tile:42,10' },
    { do: 'take', item: 'CopperOre', count: 1, where: 'area:32,0,32' },
    { do: 'store', item: 'Wood', where: C2 },
  ]) {
    const r = await runPick(cStore, goal);
    ok(!r.h && !r.turns.length, 'chest non-named or other chest skipped ' + JSON.stringify(goal));
  }

  // (2) Maintenance 2-A place matching & protocol-invalid answer blocking + index preservation
  const mStore = storeOf([...maintFail(), ...maintFail('u1', { act: 'maintain.upgrade', item: 'CopperSword', where: U1, tile: [3, 4], way_id: 64 })]);
  for (const goal of [
    { do: 'maintain', mode: 'repair', all: true, where: M1 },
    { do: 'maintain', mode: 'repair', slots: [1, 3], where: M1 },
    { do: 'maintain', mode: 'salvage', item: 'CopperMiningPick', slot: 2, where: M1 },
    { do: 'maintain', mode: 'upgrade', item: 'CopperSword', slot: 0, where: U1 },
  ]) {
    const r = await runPick(mStore, goal);
    ok(r.turns.length === 1 && r.h.log.asked_groups[0] === 'maintain|' + goal.where, 'maintain 2-A matches ' + JSON.stringify(goal));
  }
  for (const bad of [
    { do: 'maintain', mode: 'recover', item: 'CopperSword', slot: 0, where: U1 },
    { do: 'maintain', mode: 'repair', all: true, where: 'station:SalvageAndRepairStation' },
    { do: 'maintain', mode: 'repair', all: true, where: M2 },
    { do: 'maintain', mode: 'repair', all: true, where: U1 },
    { do: 'maintain', mode: 'upgrade', item: 'CopperSword', slot: 0, where: M1 },
    { do: 'take', where: C1 },
    { do: 'take', item: '', where: C1 },
    { do: 'take', item: 'null', where: C1 },
    { do: 'take', item: 'CopperOre', count: 0, where: C1 },
    { do: 'take', item: 'CopperOre', keep: 1, where: C1 },
    { do: 'maintain', mode: 'upgrade', item: 'CopperSword', where: U1 },
    { do: 'maintain', mode: 'salvage', slot: 2, where: M1 },
    { do: 'maintain', mode: 'repair', slots: [], where: M1 },
    { do: 'maintain', mode: 'repair', slots: [1], all: true, where: M1 },
  ]) {
    const r = await runPick(storeOf([...chestFail(), ...maintFail(), ...maintFail('u1', { act: 'maintain.upgrade', item: 'CopperSword', where: U1, tile: [3, 4], way_id: 64 })]), bad);
    ok(!r.h && !r.turns.length, 'excluded or protocol-invalid step causes 0 calls: ' + JSON.stringify(bad));
  }
  // Preserves plan index i when an invalid step precedes a valid step
  const withBadFirst = answerSteps({ decision: 'set', plan: [{ do: 'take', where: C1 }, { do: 'store', where: C1 }] });
  ok(withBadFirst.length === 1 && withBadFirst[0].i === 1 && withBadFirst[0].do === 'store', 'protocol-invalid step omitted while preserving later step index i');

  // (3) run entry filter: empty noPathLive skips pure chest/maintain
  ok(!(await runPick(cStore, { do: 'store', where: C1 }, { noPathLive: new Set() })).h, 'empty noPathLive skips chest recheck');
  ok(!(await runPick(mStore, { do: 'maintain', mode: 'repair', all: true, where: M1 }, { noPathLive: new Set() })).h, 'empty noPathLive skips maintain recheck');

  // (4) Deduplication within one plan + perDecision cap (3) + seen slot fill
  const bothStore = storeOf([...chestFail(), ...maintFail(), ...maintFail('u1', { act: 'maintain.upgrade', item: 'CopperSword', where: U1, tile: [3, 4], way_id: 64 })]);
  const dedupChest = await runPick(bothStore, null, { first: { decision: 'set', plan: [
    { do: 'take', item: 'CopperOre', count: 5, where: C1Named },
    { do: 'store', item: 'Wood', where: C1 },
    { do: 'maintain', mode: 'repair', all: true, where: M1 },
    { do: 'maintain', mode: 'salvage', item: 'CopperMiningPick', slot: 2, where: M1 },
  ] } });
  ok(dedupChest.turns.length === 1 && dedupChest.h.log.asked_groups.length === 2
    && dedupChest.h.log.asked_groups[0] === 'chest|' + C1 && dedupChest.h.log.asked_groups[1] === 'maintain|' + M1,
    'same chest take+store and same station repair+salvage deduplicate to 1 group each');
  const farmEvs = [0, 1].flatMap(x => [gs('f' + x, 'farm:SeedA'), rangeFail('f' + x, 'tile:' + x + ',0', [[x, 0, 'Dirt']]), ge('f' + x, 'farm:SeedA', 'blocked')]);
  const mixStore = storeOf([...farmEvs, ...chestFail(), ...maintFail(), ...maintFail('u1', { act: 'maintain.upgrade', item: 'CopperSword', where: U1, tile: [3, 4], way_id: 64 })], [[0, 0], [1, 0]]);
  const mixFirst = { decision: 'set', plan: [
    { do: 'farm', mode: 'plant', item: 'SeedA', where: 'farm' },
    { do: 'store', where: C1 },
    { do: 'maintain', mode: 'repair', all: true, where: M1 },
    { do: 'maintain', mode: 'upgrade', item: 'CopperSword', slot: 0, where: U1 },
  ] };
  const mix1 = await runPick(mixStore, null, { first: mixFirst });
  const mix1Ids = mix1.h.log.groups.flatMap(g => g.ids).map(id => ({ id }));
  const mix2 = await runPick(mixStore, null, { first: mixFirst, shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: mix1Ids }) });
  ok(mix1.h.log.asked_groups.length === 3 && mix1.h.log.asked_groups[0].startsWith('farm.') && mix1.h.log.asked_groups[2] === 'chest|' + C1
    && mix2.h.log.present === 3 && mix2.h.log.asked_groups.length === 2 && mix2.h.log.asked_groups[0] === 'maintain|' + M1 && mix2.h.log.asked_groups[1] === 'maintain|' + U1,
    'mixed cap=3 prioritizes farm then fills freed slots with unseen chest/maintain groups');

  // (5) staleOf place-unit clearing
  const chestStaleByStore = storeOf([...chestFail(), gs('ok1', 'store:Wood'), ge('ok1', 'store:Wood', 'completed', { acts: [{ act: 'store', item: 'Wood', where: C1, ok: 1 }] })]);
  const chestStaleByTakeSkill = storeOf([...chestFail(), gs('ok2', 'farm:SeedA'), ge('ok2', 'farm:SeedA', 'completed', { acts: [{ act: 'take', item: 'SeedA', where: C1Named, ok: 1 }] })]);
  const chestLiveOther = storeOf([...chestFail(), gs('ok3', 'store:Wood'), ge('ok3', 'store:Wood', 'completed', { acts: [{ act: 'store', item: 'Wood', where: C2, ok: 1 }] })]);
  const chestLiveUnk = storeOf([...chestFail(), gs('ok4', 'store:Wood'), ge('ok4', 'store:Wood', 'completed', { acts: [{ act: 'store', item: 'Wood', where: C1 }] })]);
  const chestLiveZero = storeOf([...chestFail(), gs('ok5', 'store:Wood'), ge('ok5', 'store:Wood', 'completed', { acts: [{ act: 'store', item: 'Wood', where: C1, ok: 0 }] })]);
  const chestOpen = storeOf(chestFail('open1', { open: true }));
  ok(!(await runPick(chestStaleByStore, { do: 'store', where: C1 })).h, 'later store at same chest clears take failure');
  ok(!(await runPick(chestStaleByTakeSkill, { do: 'store', where: C1 })).h, 'later farm TakeSkill at same chest clears failure');
  ok((await runPick(chestLiveOther, { do: 'store', where: C1 })).turns.length === 1, 'success at other chest does not clear failure');
  ok((await runPick(chestLiveUnk, { do: 'store', where: C1 })).turns.length === 1, 'okUnknown does not clear failure');
  ok((await runPick(chestLiveZero, { do: 'store', where: C1 })).turns.length === 1, 'ok=0 does not clear failure');
  ok(!(await runPick(chestOpen, { do: 'store', where: C1 })).h, 'open run failure is skipped');

  const maintStaleBySalvage = storeOf([...maintFail(), gs('mok1', 'maintain'), ge('mok1', 'maintain', 'completed', { acts: [{ act: 'maintain.salvage', item: 'CopperMiningPick', where: M1, ok: 1 }] })]);
  const maintLiveOther = storeOf([...maintFail(), gs('mok2', 'maintain'), ge('mok2', 'maintain', 'completed', { acts: [{ act: 'maintain.repair', item: 'IronPick', where: M2, ok: 1 }] })]);
  ok(!(await runPick(maintStaleBySalvage, { do: 'maintain', mode: 'repair', all: true, where: M1 })).h, 'later salvage at same station clears repair failure');
  ok((await runPick(maintLiveOther, { do: 'maintain', mode: 'repair', all: true, where: M1 })).turns.length === 1, 'success at other station does not clear failure');

  // (6) H1 (way_id, way_at) identity & ordinary approach exclusion
  ok(!(await runPick(cStore, { do: 'store', where: C1 }, { noPathLive: new Set(['51,99,99']) })).h, 'matching way_id with different way_at does not re-ask');
  ok(!(await runPick(storeOf(chestFail('ord', { why_code: 'approach', state: {} })), { do: 'store', where: C1 })).h, 'ordinary in-view approach failure does not re-ask');

  // (7a) structured exposure via goal_facts fail_refs for chest & maintain (text-only negative, fail_refs positive)
  const chestGoal = { do: 'store', where: C1 };
  const maintGoal = { do: 'maintain', mode: 'repair', all: true, where: M1 };
  const cActId = cStore.rows().find(r => r.kind === 'act' && r.act === 'take').id;
  const mActId = mStore.rows().find(r => r.kind === 'act' && r.act === 'maintain.repair').id;
  for (const [label, rep, gf] of [
    ['chest step_end', { wake: { trigger: 'goal_stalled' }, timeline: [{ kind: 'step_end', ago_s: 0, goal: '상자에서 꺼내기 CopperOre 5개 · chest:42,10', outcome: 'blocked', basis: '지목 상자 접근: 아는 길 없음' }] },
      goalFacts({ last: { do: 'take', item: 'CopperOre', mode: '', where: 'chest:42,10', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: true, items: [] }, shown_fail_refs: [{ id: cActId }] })],
    ['chest store named', { wake: { trigger: 'goal_stalled' }, timeline: [{ kind: 'step_end', ago_s: 0, goal: '기지 상자에 Wood 보관 chest:InventoryChest@42,10', outcome: 'blocked', basis: '기억한 상자 chest:42,10로 가지 못함: 길 못 찾음' }] },
      goalFacts({ last: { do: 'store', item: 'Wood', mode: '', where: 'chest:42,10', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: true, items: [] }, shown_fail_refs: [{ id: cActId }] })],
    ['chest stopped', { wake: { trigger: 'goal_stalled' }, timeline: [{ kind: 'step_end', ago_s: 0, step: 'take CopperOre 5 chest:42,10', outcome: 'blocked', basis: '가는 길에서 막힘' }], state: { work: { plan: { stopped: { at: 'take CopperOre 5 chest:42,10', why: '붙잡힘' } } } } },
      goalFacts({ stopped: { at_do: 'take', at_item: 'CopperOre', answer_report: 0, move_blocked: true, items: [] }, shown_fail_refs: [{ id: cActId }] })],
  ]) {
    const textOnly = await runPick(cStore, chestGoal, { baseTurn: JSON.stringify(rep) });
    const body = { report_id: 1, goal_rev: 1, report: rep, goal_facts: gf };
    const a = assemble({ body, brief: '' }, { side: readSideBundle(body, rep) });
    const withRef = await runPick(cStore, chestGoal, { shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: a.failRefs }) });
    ok(textOnly.turns.length === 1 && !withRef.turns.length && withRef.h?.log.not_asked === 'present',
      'chest access report (text-only negative, goal_facts.shown_fail_refs positive): ' + label);
  }
  for (const nonAccess of [
    { timeline: [{ kind: 'step_end', ago_s: 0, goal: '상자에서 꺼내기 CopperOre 5개 · chest:42,10', outcome: 'blocked', basis: '열어 보니 기억과 다름: CopperOre 기억 5개 → 지금 0개' }] },
    { timeline: [{ kind: 'step_end', ago_s: 0, goal: '기지 상자에 보관 chest:42,10', outcome: 'blocked', basis: '열어 보니 Wood 5개가 다 들어가지 않음(지금 넣을 수 있는 양 0개)' }] },
    { timeline: [{ kind: 'step_end', ago_s: 0, goal: '기지 상자에 보관 chest:42,10', outcome: 'blocked', basis: '아는 상자 1곳 모두 빈 칸 없다고 봄' }] },
  ]) {
    const r = await runPick(cStore, chestGoal, { baseTurn: JSON.stringify(nonAccess) });
    ok(r.turns.length === 1, 'chest non-access block does NOT hide previous access failure: ' + nonAccess.timeline[0].basis);
  }
  for (const [label, rep, gf] of [
    ['maintain step_end', { wake: { trigger: 'goal_stalled' }, timeline: [{ kind: 'step_end', ago_s: 0, goal: `장비 정비 salvage 1회 · item=CopperMiningPick · slot=2 · where=${M1}`, outcome: 'blocked', basis: '정비 시설 접근: 아는 길 없음' }] },
      goalFacts({ last: { do: 'maintain', item: 'CopperMiningPick', mode: 'salvage', where: M1, outcome: 'blocked', in_timeline: true, slot: 2, answer_report: 0, move_blocked: true, items: [] }, shown_fail_refs: [{ id: mActId }] })],
    ['maintain stopped', { wake: { trigger: 'periodic' }, timeline: [], state: { work: { plan: { stopped: { at: `maintain ${M1} mode=repair all=true`, why: '붙잡힘 — 정비 시설로 가지 못함' } } } } },
      goalFacts({ stopped: { at_do: 'maintain', at_item: '', answer_report: 0, move_blocked: true, items: [] }, shown_fail_refs: [{ id: mActId }] })],
  ]) {
    const textOnly = await runPick(mStore, maintGoal, { baseTurn: JSON.stringify(rep) });
    const body = { report_id: 1, goal_rev: 1, report: rep, goal_facts: gf };
    const a = assemble({ body, brief: '' }, { side: readSideBundle(body, rep) });
    const withRef = await runPick(mStore, maintGoal, { shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: a.failRefs }) });
    ok(textOnly.turns.length === 1 && !withRef.turns.length && withRef.h?.log.not_asked === 'present',
      'maintain access report (text-only negative, goal_facts.shown_fail_refs positive): ' + label);
  }
  for (const nonAccess of [
    { timeline: [{ kind: 'step_end', ago_s: 0, goal: `장비 정비 repair 전체 · where=${M1}`, outcome: 'blocked', basis: '수리 대상 장비가 모두 이미 최대 내구도임' }] },
    { timeline: [{ kind: 'step_end', ago_s: 0, goal: `장비 정비 repair 전체 · where=${M1}`, outcome: 'blocked', basis: '수리 재료 ScrapPart 부족' }] },
    { timeline: [{ kind: 'step_end', ago_s: 0, goal: `장비 정비 upgrade 1회 · item=CopperSword · slot=0 · where=${U1}`, outcome: 'blocked', basis: '기존 미회수 강화 물품이 자기 업그레이드 칸에 남아 있음' }] },
  ]) {
    const g = nonAccess.timeline[0].goal.includes(U1) ? { do: 'maintain', mode: 'upgrade', item: 'CopperSword', slot: 0, where: U1 } : maintGoal;
    const r = await runPick(mStore, g, { baseTurn: JSON.stringify(nonAccess) });
    ok(r.turns.length === 1, 'maintain non-access block does NOT hide previous access failure: ' + nonAccess.timeline[0].basis);
  }

  // (7b) structured chest no-way exposure via body.stock.noway_shown & select FACTS_HEAD
  const cDepStore = storeOf(chestFail('dep', { where: C2, tile: [10, 20], way_id: 55 }), null);
  const liveDep = new Set(['51,42,10', '55,10,20', '56,31,16']);
  const mkStock = (nowayShown) => ({
    v: 2,
    scopes: { know: { label: '아는 상자 합(남의 몫 포함)', summed: 1, items: {}, noway: [], unseen: [] } },
    outside_lines: [], stations: [], chests: [],
    ...(nowayShown ? { noway_shown: nowayShown } : {}),
  });
  const tbRep = { state: { world: { team: { base: ['[본 기지] 가는 길 없는 상자 [장비] chest:InventoryChest@42,10 빈 칸 11/18: CopperOre 5 — 2분 전 (10,20)에서 길 못 찾음'] } } } };
  const tbAsm = assemble({ body: { report_id: 1, goal_rev: 1, report: tbRep }, brief: '' }, { side: readSideBundle({ stock: mkStock({ base: [[42, 10]], chests: [] }) }, tbRep) });
  const tbMissingBaseRep = { state: { world: { team: { base: [] } } } };
  const tbMissingBaseAsm = assemble({ body: { report_id: 1, goal_rev: 1, report: tbMissingBaseRep }, brief: '' }, { side: readSideBundle({ stock: mkStock({ base: [[42, 10]], chests: [] }) }, tbMissingBaseRep) });
  ok((await runPick(cStore, chestGoal, { shown: collectShown({ world: 'w0a', member: 'claude', reportNoWayChests: tbAsm.noWayChests }), noPathLive: liveDep })).h?.log.not_asked === 'present'
    && (await runPick(cStore, chestGoal, { baseTurn: JSON.stringify(tbRep), noPathLive: liveDep })).turns.length === 1
    && tbMissingBaseAsm.noWayChests.length === 0
    && (await runPick(cDepStore, { do: 'store', where: C2 }, { shown: collectShown({ world: 'w0a', member: 'claude', reportNoWayChests: tbAsm.noWayChests }), noPathLive: liveDep })).turns.length === 1,
    'state.world.team.base structured stock.noway_shown.base hides (42,10), text-only or empty team.base re-asks, departure (10,20) not hidden');

  const chestsRep = { state: { world: { chests: ['상자 (42,10) CopperOre 5 — 가는 길 없음(2분 전 (10,20)에서)', '상자 (99,99) Wood 1'] } } };
  const chestsAsm = assemble({ body: { report_id: 1, goal_rev: 1, report: chestsRep }, brief: '' }, { side: readSideBundle({ stock: mkStock({ base: [], chests: [[42, 10, 0]] }) }, chestsRep) });
  const cutDropSel = { on: () => true, select: (s) => ({ report: { state: { world: { chests: [chestsRep.state.world.chests[1]] } } }, brief: '', varying: '', split: false, facts: '', cuts: [{ id: 'chests', idx: [1] }], side: s.side, noWayChests: [] }) };
  const chestsCutAsm = assemble({ selector: cutDropSel, body: { report_id: 1, goal_rev: 1, report: chestsRep }, brief: '' }, { side: readSideBundle({ stock: mkStock({ base: [], chests: [[42, 10, 0]] }) }, chestsRep) });
  ok((await runPick(cStore, chestGoal, { shown: collectShown({ world: 'w0a', member: 'claude', reportNoWayChests: chestsAsm.noWayChests }), noPathLive: liveDep })).h?.log.not_asked === 'present'
    && chestsCutAsm.noWayChests.length === 0
    && (await runPick(cStore, chestGoal, { shown: collectShown({ world: 'w0a', member: 'claude', reportNoWayChests: chestsCutAsm.noWayChests }), noPathLive: liveDep })).turns.length === 1
    && (await runPick(cDepStore, { do: 'store', where: C2 }, { shown: collectShown({ world: 'w0a', member: 'claude', reportNoWayChests: chestsAsm.noWayChests }), noPathLive: liveDep })).turns.length === 1,
    'state.world.chests[] structured stock.noway_shown.chests hides surviving line (42,10), drops when select cut removes line, ignores departure (10,20)');

  const c31Store = storeOf(chestFail('c31', { where: 'chest:31,16', tile: [31, 16], way_id: 56 }));
  const c31ActId = c31Store.rows().find(r => r.kind === 'act' && r.act === 'take').id;
  const evRep = { timeline: [{ kind: 'event', seq: 1, ago_s: 0, text: '재료를 찾지 못함 — 가는 길 없는 상자 (31,16)에 5·(42,10)에 2' }] };
  const evAsm = assemble({ body: { report_id: 1, goal_rev: 1, report: evRep }, brief: '' }, {
    side: readSideBundle({ goal_facts: goalFacts({ shown_fail_refs: [{ id: c31ActId }, { id: cActId }] }), events_facts: eventsFacts() }, evRep),
  });
  ok((await runPick(c31Store, { do: 'store', where: 'chest:31,16' }, { shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: evAsm.failRefs }), noPathLive: liveDep })).h?.log.not_asked === 'present'
    && (await runPick(cStore, chestGoal, { shown: collectShown({ world: 'w0a', member: 'claude', reportRefs: evAsm.failRefs }), noPathLive: liveDep })).h?.log.not_asked === 'present'
    && (await runPick(cStore, chestGoal, { baseTurn: JSON.stringify(evRep), noPathLive: liveDep })).turns.length === 1,
    'timeline event suppresses via structured goal_facts.shown_fail_refs only (text-only negative re-asks)');

  const selFactsShow = { on: () => true, select: (s) => ({ report: s.report, brief: '', varying: '', split: false, facts: '- CopperOre: 가는 길 없는 상자 (31,16)에 5·(42,10)에 2', cuts: [], side: s.side, noWayChests: ['chest:31,16', 'chest:42,10'] }) };
  const selFactsEmpty = { on: () => true, select: (s) => ({ report: s.report, brief: '', varying: '', split: false, facts: '', cuts: [], side: s.side, noWayChests: ['chest:31,16', 'chest:42,10'] }) };
  const sfRep = { state: { body: { me: { tile: '0,0' } } } };
  const sfShowAsm = assemble({ selector: selFactsShow, body: { report_id: 1, goal_rev: 1, report: sfRep }, brief: '' }, { report: sfRep, side: readSideBundle({}, sfRep) });
  const sfEmptyAsm = assemble({ selector: selFactsEmpty, body: { report_id: 1, goal_rev: 1, report: sfRep }, brief: '' }, { report: sfRep, side: readSideBundle({}, sfRep) });
  ok((await runPick(c31Store, { do: 'store', where: 'chest:31,16' }, { shown: collectShown({ world: 'w0a', member: 'claude', reportNoWayChests: sfShowAsm.noWayChests }), noPathLive: liveDep })).h?.log.not_asked === 'present'
    && (await runPick(cStore, chestGoal, { shown: collectShown({ world: 'w0a', member: 'claude', reportNoWayChests: sfShowAsm.noWayChests }), noPathLive: liveDep })).h?.log.not_asked === 'present'
    && sfEmptyAsm.noWayChests.length === 0,
    'select FACTS_HEAD structured noWayChests hides (31,16) and (42,10) when facts are emitted, empty when facts are omitted');

  const nonProducer = JSON.stringify({
    chat: [{ text: '가는 길 없는 상자 chest:InventoryChest@42,10 (42,10)에 5' }],
    last_decision: { what: '가는 길 없는 상자 (42,10)에 5' },
    team: { shared: ['CopperOre: 지금 5 (가는 길 없는 상자 몫 5는 뺌)'] },
    places: ['chest:InventoryChest@42,10 (42,10)'],
    events: ['가는 길 없는 상자 (99,99)에 5'],
  });
  ok((await runPick(cStore, chestGoal, { baseTurn: nonProducer })).turns.length === 1, 'chat, last_decision, team.shared, places, and other chest do NOT cause false positive');

  // (7c) structured carry cross-operation & earlier live row + memquery/memrender failRefs for empty-item store
  const cMultiStore = storeOf([...chestFail('r1', { act: 'take', item: 'CopperOre' }), ...chestFail('r2', { act: 'store', item: '' })]);
  const carried1 = await runPick(cStore, { do: 'take', item: 'CopperOre', count: 5, where: C1 }, { deadlineMs: 1 });
  const carriedObj = carried1.fr.takeCarried('w0a/claude');
  const carriedShown = collectShown({ world: 'w0a', member: 'claude', carriedRefs: carriedObj.refs });
  ok(carriedObj.text.includes('같은 자리에서') && carriedObj.text.includes('상자 꺼내기 CopperOre(chest:42,10): 상자까지 가지 못함') && carriedObj.refs.length === 1,
    'carry text uses place header, chest fact line, and emits structured ref');
  ok((await runPick(cStore, { do: 'store', where: C1 }, { shown: carriedShown })).h?.log.not_asked === 'present', 'carried take hides next-turn store at same chest via structured ref');
  ok((await runPick(cStore, { do: 'take', item: 'TinOre', count: 1, where: C1 }, { shown: carriedShown })).h?.log.not_asked === 'present', 'carried take CopperOre hides next-turn take TinOre at same chest via structured ref');
  ok((await runPick(cMultiStore, { do: 'store', where: C1 }, { shown: carriedShown })).h?.log.not_asked === 'present', 'carried earlier live failure row still marks place present when a newer failure exists');
  const emptyStoreFail = storeOf(chestFail('emp', { act: 'store', item: '', why: '지목 상자 접근: 길 없음' }));
  const qEmptyStore = runQueries(contextOf(emptyStoreFail, { world: 'w0a', member: 'claude', tile: [42, 10] }), [{ q: 'follow', id: 'e:2' }]);
  ok(qEmptyStore.text.includes('store 막힘 (where chest:42,10)') && qEmptyStore.failRefs.some(r => r.id === 2)
    && (await runPick(emptyStoreFail, { do: 'take', item: 'CopperOre', count: 1, where: C1 }, { shown: collectShown({ world: 'w0a', member: 'claude', frontRefs: qEmptyStore.failRefs }) })).h?.log.not_asked === 'present',
    'memquery/memrender emits failRefs for empty-item store act and hides cross-op take at same chest');

  // (8) hostChain & automatic selection attribution blocking
  const cCorr = [
    chat('옆 상자 써'), order('옆 상자 써', '따름', 3),
    gs('cfix', 'store:Wood', { source: 'llm:claude#3' }),
    planRes(3, `store Wood ${C2}`),
    ge('cfix', 'store:Wood', 'completed', { acts: [{ act: 'store', item: 'Wood', where: C2, ok: 1 }] }),
  ];
  const cGood = failGroups(storeOf([...chestFail(), ...cCorr]), answerSteps({ decision: 'set', goal: chestGoal }), { noPathLive: live })[0];
  ok(cGood.chain.fixed && factsText([cGood], { store: storeOf(cCorr) }).includes('바로잡아 성공으로 이어진 말')
    && factsText([cGood], { store: storeOf(cCorr) }).includes(`완료: ${C2}에서 작업 성공`), 'chest host correction chain attached');

  const cUnres = [chat('옆 상자 써'), order('옆 상자 써', '따름', 3), planRes(3, `store Wood ${C2}`)];
  const cOpen = failGroups(storeOf([...chestFail(), ...cUnres]), answerSteps({ decision: 'set', goal: chestGoal }), { noPathLive: live })[0];
  ok(!cOpen.chain.fixed && cOpen.chain.open.length === 1 && factsText([cOpen], { store: storeOf(cUnres) }).includes('따랐으나 그때 해결 못 함'),
    'chest unresolved host link');

  const cDoneElse = failGroups(storeOf([...chestFail(), ...cCorr.slice(2)]), answerSteps({ decision: 'set', goal: chestGoal }), { noPathLive: live })[0];
  ok(!cDoneElse.chain.fixed && cDoneElse.chain.doneElse?.where === C2, 'chest doneElse without host speech');

  // ScrapFetch inside maintain run and TakeSkill inside farm run must NOT become chest doneElse
  const foreignRuns = [
    gs('fm', 'maintain', { source: 'llm:claude#4' }),
    ge('fm', 'maintain', 'completed', { acts: [{ act: 'take', item: 'ScrapPart', where: C2, ok: 1 }] }),
    gs('ff', 'farm:SeedA', { source: 'llm:claude#5' }),
    ge('ff', 'farm:SeedA', 'completed', { acts: [{ act: 'take', item: 'SeedA', where: C2, ok: 1 }] }),
  ];
  const cNoForeign = failGroups(storeOf([...chestFail(), ...foreignRuns]), answerSteps({ decision: 'set', goal: chestGoal }), { noPathLive: live })[0];
  ok(!cNoForeign.chain.doneElse, 'maintain ScrapFetch and farm TakeSkill do not pollute chest doneElse');

  // Attribution blocking when auto-select or unrecoverable prior segment mixes in
  const cAutoFinal = structuredClone(cCorr);
  cAutoFinal[3].d.goal = `store Wood base:main → store Wood ${C2}`;
  ok(!failGroups(storeOf([...chestFail(), ...cAutoFinal]), answerSteps({ decision: 'set', goal: chestGoal }), { noPathLive: live })[0].chain.fixed,
    'chest final plan mixing base:main blocks attribution');

  const cPriorAuto = structuredClone(cCorr);
  cPriorAuto[2].kind = 'goal_continue';
  cPriorAuto[4].d.resets = 1;
  cPriorAuto.unshift(gs('cfix', 'store:Wood', { source: 'llm:claude#2' }), planRes(2, 'store Wood'));
  ok(!failGroups(storeOf([...chestFail(), ...cPriorAuto]), answerSteps({ decision: 'set', goal: chestGoal }), { noPathLive: live })[0].chain.fixed,
    'chest prior goal_continue segment with omitted where blocks attribution');

  const cPriorHost = structuredClone(cCorr);
  cPriorHost[2].kind = 'goal_continue';
  cPriorHost[4].d.resets = 1;
  cPriorHost.unshift(gs('cfix', 'store:Wood', { source: 'host' }));
  ok(!failGroups(storeOf([...chestFail(), ...cPriorHost]), answerSteps({ decision: 'set', goal: chestGoal }), { noPathLive: live })[0].chain.fixed,
    'chest unrecoverable prior host segment blocks attribution');

  // Maintenance host correction + bare station attribution guard
  const mCorr = [
    chat('다른 수리대 써'), order('다른 수리대 써', '따름', 3),
    gs('mfix', 'maintain', { source: 'llm:claude#3' }),
    planRes(3, `maintain ${M2} mode=repair all=true`),
    ge('mfix', 'maintain', 'completed', { acts: [{ act: 'maintain.repair', item: 'IronPick', where: M2, ok: 1 }] }),
  ];
  const mGood = failGroups(storeOf([...maintFail(), ...mCorr]), answerSteps({ decision: 'set', goal: maintGoal }), { noPathLive: live })[0];
  ok(mGood.chain.fixed && factsText([mGood], { store: storeOf(mCorr) }).includes(`완료: ${M2}에서 작업 성공`), 'maintain host correction chain attached');
  const mBareMix = structuredClone(mCorr);
  mBareMix[3].d.goal = `maintain station:SalvageAndRepairStation mode=repair → maintain ${M2} mode=repair all=true`;
  ok(!failGroups(storeOf([...maintFail(), ...mBareMix]), answerSteps({ decision: 'set', goal: maintGoal }), { noPathLive: live })[0].chain.fixed,
    'maintain final plan mixing bare station kind blocks attribution');

  // (9) keptPlace & empty-item formatting
  const mEmptyFact = factsText([mGood], { store: storeOf(mCorr) });
  ok(mEmptyFact.includes(`정비 수리(${M1}): 시설까지 가지 못함`) && !mEmptyFact.includes(`정비 수리 (${M1})`),
    'maintain empty-item fact line has no extra space');
  // maintain salvage batch forms (from:"unused" and slots:[...]) match approach_no_path recheck without requiring item
  for (const [label, goal] of [
    ['salvage from:unused', { do: 'maintain', mode: 'salvage', from: 'unused', where: M1 }],
    ['salvage from:unused + count', { do: 'maintain', mode: 'salvage', from: 'unused', count: 5, where: M1 }],
    ['salvage from:unused + item', { do: 'maintain', mode: 'salvage', from: 'unused', item: 'CopperSword', count: 2, where: M1 }],
    ['salvage slots', { do: 'maintain', mode: 'salvage', slots: [10, 11], where: M1 }],
  ]) {
    const steps = answerSteps({ decision: 'set', goal });
    const fg = failGroups(mStore, steps, { noPathLive: live });
    const picked = await runPick(mStore, goal);
    ok(steps.length === 1 && fg.length === 1 && picked.turns.length === 1 && picked.h.facts.includes(M1),
      `maintain ${label} matches approach_no_path recheck`, JSON.stringify({ steps, fgLen: fg.length, turns: picked.turns.length }));
  }
  const keptSameChestOtherOp = await runPick(cStore, { do: 'take', item: 'CopperOre', count: 5, where: C1 }, {
    reply: { decision: 'set', goal: { do: 'store', item: 'Wood', where: C1Named } },
  });
  const movedOtherChest = await runPick(cStore, { do: 'take', item: 'CopperOre', count: 5, where: C1 }, {
    reply: { decision: 'set', goal: { do: 'store', item: 'Wood', where: C2 } },
  });
  const movedAutoChest = await runPick(cStore, { do: 'take', item: 'CopperOre', count: 5, where: C1 }, {
    reply: { decision: 'set', goal: { do: 'store', item: 'Wood' } },
  });
  ok(keptSameChestOtherOp.h.log.kept_place === true && movedOtherChest.h.log.kept_place === false && movedAutoChest.h.log.kept_place === false,
    'keptPlace tracks chest by place across operations and clears on other chest or auto-select');
}

console.log('15. in-base peer failure recheck');
{
  const W_PEER = 'w_peer';
  const NAMES = { claude: 'Claude', gemini: 'Gemini', gpt: 'ChatGPT' };
  const F1 = 'station:Furnace@16,-1', F2 = 'station:Furnace@25,-1';
  const C1 = 'chest:12,-3', C2 = 'chest:30,-3';
  const M1 = 'station:SalvageAndRepairStation@8,-2';

  let mkSeq = 0;
  const mkStore = (evs, member = 'claude', plots = null) => {
    const wDir = path.join(TMP, `peerw-${++mkSeq}`);
    const d = path.join(wDir, member);
    fs.mkdirSync(d, { recursive: true });
    if (plots) fs.writeFileSync(path.join(wDir, 'farm-plots.json'), JSON.stringify({ plots: plots.map(([x, y]) => [x, y, 0]) }));
    const idx = new MemIndex(d, null);
    evs.forEach((e, i) => idx.add({ id: e.id ?? (i + 1), t: e.t ?? (1_800_000_000 + i * 10), play: e.play ?? (10 + i), sess: e.sess || 's1', src: e.src || 'game', ents: [], ...e }));
    return new FileStore(idx, { dir: d, member });
  };
  const gsT = (run, key, t, d = {}) => ({ kind: 'goal_start', run, t, d: { key, source: 'llm:claude#1', ...d } });
  const geT = (run, key, t0, t1, outcome = 'blocked', d = {}) => ({ kind: 'goal_end', run, t: t1, d: { run, key, outcome, t0, t1, ...d } });
  const actT = (run, t, d) => ({ kind: 'act', run, t, d: { v: 1, ...d } });

  const peerFarmGmEvs = (tFail = 100, { open = false, tiles = [[15, -6, 'CrystalGround']], seed = 'HeartBerrySeed', run = 'pf.1', where = 'farm' } = {}) => [
    gsT(run, `farm:${seed}`, tFail - 5, { mode: 'plant', where }),
    actT(run, tFail, {
      act: 'farm.plant', key: `farm:${seed}`, item: seed, step_item: seed, res: 'fail',
      target: { type: 'area', name: '공용 밭', where }, tile: [tiles[0][0], tiles[0][1]],
      state: { cut: { [tiles[0][2]]: tiles.length }, cut_tiles: tiles, seed_grounds: ['Dirt'] },
      why: '범위 안 심을 빈 칸 0', why_code: 'area_done',
    }),
    ...(open ? [] : [geT(run, `farm:${seed}`, tFail - 5, tFail + 5, 'blocked', { mode: 'plant', where })]),
  ];
  const peerFarmNsEvs = (tFail = 100, { open = false, tile = [14, -5], mode = 'plant', item = 'HeartBerrySeed', run = 'pns.1' } = {}) => [
    gsT(run, item ? `farm:${item}` : 'farm', tFail - 5, { mode, where: 'farm' }),
    actT(run, tFail, {
      act: `farm.${mode}`, key: item ? `farm:${item}` : 'farm', item, step_item: item, res: 'fail',
      target: { type: 'tile', name: '밭 칸', where: 'farm' }, tile,
      state: { tileset: 'Dirt' }, why: '옆에 설 칸 없음', why_code: 'no_stand',
    }),
    ...(open ? [] : [geT(run, item ? `farm:${item}` : 'farm', tFail - 5, tFail + 5, 'blocked', { mode, where: 'farm' })]),
  ];
  const peerAccessEvs = (run, tFail, { act, key, item = '', where, tile, wayId, why, open = false, tEnd = tFail + 5, targetType = 'station', targetName = 'Furnace' }) => [
    gsT(run, key, tFail - 5),
    actT(run, tFail, {
      act, key, item, step_item: item, res: 'fail',
      target: { type: targetType, name: targetName, where }, tile,
      why, why_code: 'approach_no_path', state: { way_id: wayId, way_at: tile },
    }),
    ...(open ? [] : [geT(run, key, tFail - 5, tEnd, 'blocked', { acts: [{ act, item, where, ok: 0, fail: 1 }] })]),
  ];

  const pbl = (peersObj, activeBase = 0) => ({
    activeBase,
    peers: new Map(Object.entries(peersObj).map(([k, v]) => [k, {
      noPath: new Set(v.noPath || []),
      farmGm: v.farmGm || [],
      farmNs: v.farmNs || [],
    }])),
  });

  const runPeer = async ({ ownStore, peerStores, peerBaseLive, first, reply = first, baseTurn = 'report', shown = null, deadlineMs = 60000, noPathLive = null, nowMs = 500_000, fr = null, member = 'gemini' }) => {
    const inst = fr || createFailRecheck({ logsDir: null, now: () => nowMs });
    const turns = [];
    const loop = { answer: structuredClone(first), calls: [], rounds: [] };
    const h = await inst.run({
      loop, baseTurn, shown, recvAt: nowMs, deadlineMs, p90Sec: 10,
      member, world: W_PEER, key: `${W_PEER}/${member}`,
      ctx: { store: ownStore, recvAt: nowMs },
      noPathLive, peerBaseLive, memberNames: NAMES,
      getPeerStores: () => new Map(Object.entries(peerStores)),
      chat: async (turn) => { turns.push(turn); return { ok: true, ms: 5, text: JSON.stringify(reply) }; },
    });
    return { h, turns, loop, fr: inst };
  };

  // (1) Peer 4 kinds in-base re-ask (farm gm/ns, stage-1 facility, chest cross-op, maintain cross-op) + empty own store
  const emptyGem = mkStore([], 'gemini', [[15, -6], [16, -6], [17, -6], [14, -5], [102, 1]]);
  const claude4 = mkStore([
    ...peerFarmGmEvs(100),
    ...peerFarmNsEvs(110),
    ...peerAccessEvs('pfac.1', 120, { act: 'smelt.put', key: 'smelt:CopperOre', item: 'CopperOre', where: F1, tile: [16, -1], wayId: 42, why: '가공 시설 접근: 아는 길 없음' }),
    ...peerAccessEvs('pch.1', 130, { act: 'take', key: 'take:CopperOre', item: 'CopperOre', where: C1, tile: [12, -3], wayId: 51, why: '지목 상자 접근: 아는 길 없음', targetType: 'chest', targetName: 'chest' }),
    ...peerAccessEvs('pmt.1', 140, { act: 'maintain.repair', key: 'maintain', item: '', where: M1, tile: [8, -2], wayId: 63, why: '정비 시설 접근: 아는 길 없음', targetName: 'SalvageAndRepairStation' }),
  ], 'claude');
  const liveAll = pbl({ claude: { noPath: ['42,16,-1', '51,12,-3', '63,8,-2'], farmGm: [[15, -6, 'HeartBerrySeed', 0]], farmNs: [[14, -5, 0]] } });

  const rFarmGm = await runPeer({ ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveAll, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } });
  ok(rFarmGm.turns.length === 1 && rFarmGm.h.log.groups.length === 2
    && rFarmGm.h.log.groups.every((g) => g.source === 'peer' && g.peer_member === 'claude')
    && rFarmGm.h.facts.includes('지난 동료 실패 사실(기지 안 참고 — 네 경험이 아니며 위치·도구에 따라 다를 수 있음)')
    && rFarmGm.h.facts.includes('같은 일에서 동료가 전에 안 된 기록이 있다')
    && rFarmGm.h.facts.includes('[Claude, ') && rFarmGm.h.facts.includes('CrystalGround 땅이라 심지 못함.')
    && rFarmGm.h.facts.includes('옆에 설 칸 없음.'),
    'peer farm GroundMismatch & NoStand trigger 1 re-ask even when reporter has 0 own failures/way-memory', rFarmGm.h?.facts);

  const rFac = await runPeer({ ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveAll, first: { decision: 'set', goal: { do: 'smelt', mode: 'put', item: 'CopperOre', count: 5, where: F1 } } });
  ok(rFac.turns.length === 1 && rFac.h.facts.includes('[Claude, ') && rFac.h.facts.includes('같은 일에서') && rFac.h.facts.includes(F1),
    'peer stage-1 facility triggers 1 re-ask with peer header');

  const rChest = await runPeer({ ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveAll, first: { decision: 'set', goal: { do: 'store', item: 'Wood', where: C1 } } });
  ok(rChest.turns.length === 1 && rChest.h.facts.includes('[Claude, ') && rChest.h.facts.includes('같은 자리에서') && rChest.h.facts.includes('상자 꺼내기 CopperOre(chest:12,-3)'),
    'peer chest take failure triggers 1 re-ask on reporter store with place header');

  const rMaint = await runPeer({ ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveAll, first: { decision: 'set', goal: { do: 'maintain', mode: 'salvage', item: 'CopperPick', slot: 1, where: M1 } } });
  ok(rMaint.turns.length === 1 && rMaint.h.facts.includes('[Claude, ') && rMaint.h.facts.includes('같은 자리에서') && rMaint.h.facts.includes(`정비 수리(${M1})`),
    'peer maintain repair failure triggers 1 re-ask on reporter salvage with place header');

  // (2) Boundaries: not in peer_base_live (out-of-base / disconnected), open run, omitted where, multi-base activeBase
  const rNoLive = await runPeer({ ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: pbl({}), first: { decision: 'set', goal: { do: 'store', where: C1 } } });
  ok(!rNoLive.h && !rNoLive.turns.length, 'out-of-base / disconnected peer failure not in peer_base_live -> 0 re-ask');

  const claudeOpen = mkStore([
    ...peerFarmGmEvs(100, { open: true }),
    ...peerAccessEvs('pch.open', 130, { act: 'take', key: 'take:CopperOre', item: 'CopperOre', where: C1, tile: [12, -3], wayId: 51, why: '지목 상자 접근: 아는 길 없음', targetType: 'chest', targetName: 'chest', open: true }),
  ], 'claude');
  ok(!(await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeOpen }, peerBaseLive: liveAll, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } })).h,
    'peer open farm run does not trigger re-ask');
  ok(!(await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeOpen }, peerBaseLive: liveAll, first: { decision: 'set', goal: { do: 'store', where: C1 } } })).h,
    'peer open access run does not trigger re-ask');

  ok(!(await runPeer({ ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveAll, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed' } } })).h,
    'omitted farm where skips peer re-ask');

  const claudeOutpost = mkStore(peerFarmGmEvs(100, { tiles: [[102, 1, 'StoneGround']] }), 'claude');
  const pblBase0 = pbl({ claude: { farmGm: [[102, 1, 'HeartBerrySeed', 1]] } }, 0);
  const pblBase1 = pbl({ claude: { farmGm: [[102, 1, 'HeartBerrySeed', 1]] } }, 1);
  ok(!(await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeOutpost }, peerBaseLive: pblBase0, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } })).h
    && (await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeOutpost }, peerBaseLive: pblBase1, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } })).turns.length === 1,
    'multi-base farm matches only when peer tile baseIdx equals activeBase');

  // (3) Team-wide universal clearing (u.t0 > row.t, overlapping runs bidirectional, ok/invalid guards, delayed cutTiles, NoStand cross-mode, no ix.clean)
  const claudeSlow = mkStore(peerAccessEvs('slow.1', 100, { act: 'take', key: 'take:CopperOre', item: 'CopperOre', where: C1, tile: [12, -3], wayId: 51, why: '지목 상자 접근: 아는 길 없음', targetType: 'chest', targetName: 'chest', tEnd: 500 }), 'claude');
  const gptAfterStart = mkStore([gsT('g1', 'store:Wood', 150), geT('g1', 'store:Wood', 150, 200, 'completed', { acts: [{ act: 'store', item: 'Wood', where: C1, ok: 1 }] })], 'gpt');
  const gptBeforeStart = mkStore([gsT('g2', 'store:Wood', 50), geT('g2', 'store:Wood', 50, 500, 'completed', { acts: [{ act: 'store', item: 'Wood', where: C1, ok: 1 }] })], 'gpt');
  const gptOtherChest = mkStore([gsT('g3', 'store:Wood', 150), geT('g3', 'store:Wood', 150, 200, 'completed', { acts: [{ act: 'store', item: 'Wood', where: C2, ok: 1 }] })], 'gpt');
  const liveC1 = pbl({ claude: { noPath: ['51,12,-3'] } });
  ok(!(await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeSlow, gpt: gptAfterStart }, peerBaseLive: liveC1, first: { decision: 'set', goal: { do: 'store', where: C1 } } })).h,
    'overlapping run clearing: peer B started after A fail (t0=150 > 100) clears even though A ended at t=500 (also tests disconnected 3rd peer clearing)');
  ok((await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeSlow, gpt: gptBeforeStart }, peerBaseLive: liveC1, first: { decision: 'set', goal: { do: 'store', where: C1 } } })).turns.length === 1,
    'overlapping run guard: peer B started before A fail (t0=50 < 100) does NOT clear even though B ended at t1=500');
  ok((await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeSlow, gpt: gptOtherChest }, peerBaseLive: liveC1, first: { decision: 'set', goal: { do: 'store', where: C1 } } })).turns.length === 1,
    'success at another chest does NOT clear peer chest failure');

  // doneT / groundfix ok=0 / okUnknown / non-int coord guards
  const claudeGm = mkStore(peerFarmGmEvs(100), 'claude');
  const liveGm = pbl({ claude: { farmGm: [[15, -6, 'HeartBerrySeed', 0]] } });
  const badSuccesses = [
    mkStore([geT('b1', 'farm:HeartBerrySeed', 150, 160, 'completed', { acts: [{ act: 'farm.plant', item: 'HeartBerrySeed', ok: 0, tiles: [[15, -6]] }] })], 'gpt'),
    mkStore([geT('b2', 'farm:HeartBerrySeed', 150, 160, 'completed', { acts: [{ act: 'farm.plant', item: 'HeartBerrySeed', tiles: [[15, -6]] }] })], 'gpt'),
    mkStore([geT('b3', 'farm:HeartBerrySeed', 150, 160, 'completed', { acts: [{ act: 'farm.plant', item: 'HeartBerrySeed', ok: 1, tiles: [[15.5, -6]] }] })], 'gpt'),
    mkStore([geT('b4', 'farm', 150, 160, 'completed', { acts: [{ act: 'farm.groundfix', ok: 0, tiles: [[15, -6, 'Dirt']] }] })], 'gpt'),
  ];
  for (const bs of badSuccesses) {
    ok((await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeGm, gpt: bs }, peerBaseLive: liveGm, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } })).turns.length === 1,
      'invalid ok=0 / okUnknown / non-int farm success does NOT clear peer farm failure');
  }

  // Delayed cutTiles (old ground CrystalGround at t=300) must NOT overwrite earlier groundfix (Dirt at t=200)
  const gptGroundFix = mkStore([
    actT('gf1', 200, { act: 'farm.groundfix', key: 'farm', res: 'ok', tile: [15, -6], state: { tileset: 'Dirt' }, target: { type: 'tile', where: 'farm' } }),
    ...peerFarmGmEvs(300, { run: 'late.1', tiles: [[15, -6, 'CrystalGround']] }),
  ], 'gpt');
  ok(!(await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeGm, gpt: gptGroundFix }, peerBaseLive: liveGm, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } })).h,
    'delayed cutTiles with old ground does NOT overwrite earlier groundfix clearing');

  // NoStand cross-mode clearing (farm.water success clears farm.plant NoStand)
  const claudeNs = mkStore(peerFarmNsEvs(100, { mode: 'plant', tile: [14, -5] }), 'claude');
  const gptWaterOk = mkStore([geT('gw1', 'farm', 150, 160, 'completed', { acts: [{ act: 'farm.water', item: '', ok: 1, tiles: [[14, -5]] }] })], 'gpt');
  ok(!(await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeNs, gpt: gptWaterOk }, peerBaseLive: pbl({ claude: { farmNs: [[14, -5, 0]] } }), first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } })).h,
    'NoStand is cleared across modes by any peer farm.* success on that tile');

  // Peer ix.clean (completed partial run at same where) must NOT clear CrystalGround tile
  const claudeCleanPartial = mkStore([
    ...peerFarmGmEvs(100),
    gsT('pf.2', 'farm:HeartBerrySeed', 200, { mode: 'plant', where: 'farm' }),
    geT('pf.2', 'farm:HeartBerrySeed', 200, 210, 'completed', { mode: 'plant', where: 'farm', acts: [{ act: 'farm.plant', item: 'HeartBerrySeed', ok: 3, tiles: [[16, -6]] }] }),
  ], 'claude');
  ok((await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeCleanPartial }, peerBaseLive: liveGm, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } })).turns.length === 1,
    'peer partial completion (ix.clean) does NOT clear unfixed CrystalGround tile');

  // (4) Own priority (including decision-wide ownFarmTiles across 2 identical steps), peer merge (latest), post-present budget
  const gemOwnChestAndFarm = mkStore([
    ...peerFarmGmEvs(90),
    ...peerAccessEvs('own.ch', 95, { act: 'take', key: 'take:CopperOre', item: 'CopperOre', where: C1, tile: [12, -3], wayId: 91, why: '지목 상자 접근: 아는 길 없음', targetType: 'chest', targetName: 'chest' }),
    { kind: 'chat', sess: 's1', src: 'host', t: 100, d: { from: 'Lu', role: 'host', to: ['Gemini'], text: '옆 상자 쓰렴' } },
    { kind: 'order', sess: 's1', src: 'game', t: 101, d: { text: '옆 상자 쓰렴', now: '따름', report: 3 } },
    gsT('own.fix', 'store:Wood', 102, { source: 'llm:gemini#3' }),
    { kind: 'plan_result', sess: 's1', src: 'game', t: 103, d: { report: 3, result: 'accepted', decision: 'set', goal: `store Wood ${C2}` } },
    geT('own.fix', 'store:Wood', 102, 105, 'completed', { acts: [{ act: 'store', item: 'Wood', where: C2, ok: 1 }] }),
  ], 'gemini', [[15, -6], [16, -6], [14, -5]]);
  const rOwnWins = await runPeer({
    ownStore: gemOwnChestAndFarm, peerStores: { claude: claude4 },
    noPathLive: new Set(['91,12,-3']), peerBaseLive: liveAll,
    first: { decision: 'set', plan: [
      { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' },
      { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' },
      { do: 'store', where: C1 },
    ] },
  });
  ok(rOwnWins.h.log.groups.some((g) => g.source === 'own' && g.key === `chest|${C1}`)
    && !rOwnWins.h.log.groups.some((g) => g.source === 'peer' && g.key.includes(C1))
    && !rOwnWins.h.log.groups.some((g) => g.source === 'peer' && g.key.endsWith('|gm'))
    && rOwnWins.h.facts.includes('옆 상자 쓰렴'),
    'own priority suppresses duplicate peer chest and decision-wide ownFarmTiles across repeated steps, preserving own hostChain');

  const gptNewerChest = mkStore([
    ...peerAccessEvs('gpt.ch', 200, { act: 'take', key: 'take:IronOre', item: 'IronOre', where: C1, tile: [12, -3], wayId: 71, why: '지목 상자 접근: 아는 길 없음', targetType: 'chest', targetName: 'chest' }),
    ...peerFarmGmEvs(200, { run: 'gpt.fgm' }),
  ], 'gpt');
  const liveBothPeers = pbl({
    claude: { noPath: ['51,12,-3'], farmGm: [[15, -6, 'HeartBerrySeed', 0]] },
    gpt: { noPath: ['71,12,-3'], farmGm: [[15, -6, 'HeartBerrySeed', 0]] },
  });
  const rMerge = await runPeer({
    ownStore: emptyGem, peerStores: { claude: claude4, gpt: gptNewerChest }, peerBaseLive: liveBothPeers,
    first: { decision: 'set', plan: [{ do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' }, { do: 'store', where: C1 }] },
  });
  ok(rMerge.h.log.asked_groups.length === 2 && rMerge.h.log.asked_groups.every((k) => k.startsWith('peer|gpt|'))
    && rMerge.h.facts.includes('[ChatGPT, ') && !rMerge.h.facts.includes('[Claude, '),
    'multiple peers at same chest/tile merge to 1 group rendering latest peer (ChatGPT)');

  // Post-present budget: 2 already-present own farm groups do not crowd out unseen peer farm group on same step
  const own2Present = mkStore([
    ...peerFarmGmEvs(80, { run: 'o1', where: 'tile:16,-6', tiles: [[16, -6, 'CrystalGround']] }),
    ...peerFarmGmEvs(85, { run: 'o2', where: 'tile:14,-5', tiles: [[14, -5, 'StoneGround']] }),
  ], 'gemini', [[15, -6], [16, -6], [14, -5]]);
  const own2Groups = failGroups(own2Present, answerSteps({ goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } }), { plots: plotSet([{ x: 15, y: -6 }, { x: 16, y: -6 }, { x: 14, y: -5 }]) });
  const prevRendered = renderFacts(own2Groups, { store: own2Present, nowSec: 500, world: W_PEER, member: 'gemini' });
  const rPostPresent = await runPeer({
    ownStore: own2Present, peerStores: { claude: claudeGm }, peerBaseLive: liveGm,
    shown: collectShown({ world: W_PEER, member: 'gemini', carriedRefs: prevRendered.refs }),
    first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } },
  });
  ok(own2Groups.length === 2 && rPostPresent.turns.length === 1 && rPostPresent.h.log.present === 2
    && rPostPresent.h.log.asked_groups.length === 1 && rPostPresent.h.log.asked_groups[0] === 'peer|claude|farm.plant|HeartBerrySeed|gm',
    'post-present budgeting lets unseen peer group fill slot when 2 own groups are already present');

  // (5) Positive control + zero host speech exposure on peer recheck
  const claudeWithHost = mkStore([
    ...peerAccessEvs('ch.host', 100, { act: 'take', key: 'take:CopperOre', item: 'CopperOre', where: C1, tile: [12, -3], wayId: 51, why: '지목 상자 접근: 아는 길 없음', targetType: 'chest', targetName: 'chest' }),
    { kind: 'chat', sess: 's1', src: 'host', t: 110, d: { from: 'Lu', role: 'host', to: ['Claude'], text: '비밀 호스트 지시 다른 상자 써' } },
    { kind: 'order', sess: 's1', src: 'game', t: 111, d: { text: '비밀 호스트 지시 다른 상자 써', now: '따름', report: 5 } },
    gsT('ch.hfix', 'store:Wood', 112, { source: 'llm:claude#5' }),
    { kind: 'plan_result', sess: 's1', src: 'game', t: 113, d: { report: 5, result: 'accepted', decision: 'set', goal: `store Wood ${C2}` } },
    geT('ch.hfix', 'store:Wood', 112, 115, 'completed', { acts: [{ act: 'store', item: 'Wood', where: C2, ok: 1 }] }),
  ], 'claude');
  const posControl = failGroups(claudeWithHost, answerSteps({ goal: { do: 'store', where: C1 } }), { noPathLive: new Set(['51,12,-3']) });
  const rNoHost = await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeWithHost }, peerBaseLive: liveC1, first: { decision: 'set', goal: { do: 'store', where: C1 } } });
  ok(posControl[0]?.chain?.fixed != null
    && rNoHost.turns.length === 1 && rNoHost.h.log.groups[0].chain === null && rNoHost.h.log.groups[0].open.length === 0
    && !rNoHost.h.facts.includes('비밀 호스트 지시') && !rNoHost.h.facts.includes(C2) && !rNoHost.h.facts.includes('바로잡아'),
    'positive control verifies peer has hostChain.fixed, yet peer recheck exposes 0 chars of host speech or other-place success');

  // (6) structured chest no-way, carry revalidation + ref sync (Binding 3), namespace separation (Binding 2), multi-row preservation, mixed header split
  const mkPeerStock = (nowayShown) => ({
    v: 2,
    scopes: { know: { label: '아는 상자 합(남의 몫 포함)', summed: 1, items: {}, noway: [], unseen: [] } },
    outside_lines: [], stations: [], chests: [],
    noway_shown: nowayShown,
  });
  const tbPeerRep = { state: { world: { team: { base: ['[본 기지] 가는 길 없는 상자 chest:InventoryChest@12,-3 빈 칸 4/18: Wood 1 — 1분 전 (0,0)에서 길 못 찾음'] } } } };
  const tbPeerAsm = assemble({ body: { report_id: 1, goal_rev: 1, report: tbPeerRep }, brief: '' }, { side: readSideBundle({ stock: mkPeerStock({ base: [[12, -3]], chests: [] }) }, tbPeerRep) });
  const chPeerRep = { state: { world: { chests: ['상자 (12,-3) Wood 1 — 가는 길 없음'] } } };
  const chPeerAsm = assemble({ body: { report_id: 1, goal_rev: 1, report: chPeerRep }, brief: '' }, { side: readSideBundle({ stock: mkPeerStock({ base: [], chests: [[12, -3, 0]] }) }, chPeerRep) });
  ok((await runPeer({ ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveC1, shown: collectShown({ world: W_PEER, member: 'gemini', reportNoWayChests: tbPeerAsm.noWayChests }), first: { decision: 'set', goal: { do: 'store', where: C1 } } })).h?.log.not_asked === 'present'
    && (await runPeer({ ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveC1, shown: collectShown({ world: W_PEER, member: 'gemini', reportNoWayChests: chPeerAsm.noWayChests }), first: { decision: 'set', goal: { do: 'store', where: C1 } } })).h?.log.not_asked === 'present'
    && (await runPeer({ ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveC1, baseTurn: JSON.stringify(tbPeerRep), first: { decision: 'set', goal: { do: 'store', where: C1 } } })).turns.length === 1,
    'team.base and chests[] structured stock.noway_shown suppress peer chest re-ask (text-only negative re-asks)');

  // Turn 1 carry peer chest row #1 -> Turn 2 peer adds row #2 -> g.fails preserves row #1 -> present=true via namespaced peer ref
  const frCarry = createFailRecheck({ logsDir: null, now: () => 500_000 });
  const rCarry1 = await runPeer({ fr: frCarry, ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveC1, deadlineMs: 1, first: { decision: 'set', goal: { do: 'store', where: C1 } } });
  const carriedPeerChest = frCarry.takeCarried(`${W_PEER}/gemini`, { peerBaseLive: liveC1, ctx: { store: emptyGem }, getPeerStores: () => new Map([['claude', claude4]]) });
  const claude2Rows = mkStore([
    ...peerAccessEvs('pch.1', 130, { act: 'take', key: 'take:CopperOre', item: 'CopperOre', where: C1, tile: [12, -3], wayId: 51, why: '지목 상자 접근: 아는 길 없음', targetType: 'chest', targetName: 'chest' }).map((e, i) => ({ ...e, id: 10 + i })),
    ...peerAccessEvs('pch.2', 230, { act: 'store', key: 'store:Wood', item: 'Wood', where: C1, tile: [12, -3], wayId: 52, why: '지목 상자 접근: 길 못 찾음', targetType: 'chest', targetName: 'chest' }).map((e, i) => ({ ...e, id: 20 + i })),
  ], 'claude');
  const liveC1Both = pbl({ claude: { noPath: ['51,12,-3', '52,12,-3'] } });
  const rCarry2 = await runPeer({ ownStore: emptyGem, peerStores: { claude: claude2Rows }, peerBaseLive: liveC1Both, shown: collectShown({ world: W_PEER, member: 'gemini', carriedRefs: carriedPeerChest.refs }), first: { decision: 'set', goal: { do: 'store', where: C1 } } });
  ok(rCarry1.h?.log.not_asked === 'no_time' && carriedPeerChest.text.includes('지난 동료 실패 사실')
    && carriedPeerChest.refs.length === 1 && carriedPeerChest.refs[0].peer === 'claude' && rCarry2.h?.log.not_asked === 'present',
    'carried peer chest row #1 emits namespaced peer ref and suppresses re-ask after newer live row #2 is added');

  // Binding 2 (M-1): Own <-> peer numeric act ID namespace collision guard (identical numeric id=105 on both own and peer!)
  const peerId105 = mkStore([
    { ...gsT('p105', 'take:CopperOre', 95), id: 104 },
    { ...actT('p105', 100, { act: 'take', key: 'take:CopperOre', item: 'CopperOre', step_item: 'CopperOre', res: 'fail', target: { type: 'chest', name: 'chest', where: C1 }, tile: [12, -3], why: '지목 상자 접근: 아는 길 없음', why_code: 'approach_no_path', state: { way_id: 51, way_at: [12, -3] } }), id: 105 },
    { ...geT('p105', 'take:CopperOre', 95, 105, 'blocked'), id: 106 },
  ], 'claude');
  const ownId105 = mkStore([
    { ...gsT('o105', 'take:CopperOre', 95), id: 104 },
    { ...actT('o105', 100, { act: 'take', key: 'take:CopperOre', item: 'CopperOre', step_item: 'CopperOre', res: 'fail', target: { type: 'chest', name: 'chest', where: C1 }, tile: [12, -3], why: '지목 상자 접근: 아는 길 없음', why_code: 'approach_no_path', state: { way_id: 91, way_at: [12, -3] } }), id: 105 },
    { ...geT('o105', 'take:CopperOre', 95, 105, 'blocked'), id: 106 },
  ], 'gemini');
  const peerRef105Shown = collectShown({ world: W_PEER, member: 'gemini', carriedRefs: [{ peer: 'claude', id: 105, world: W_PEER, member: 'gemini' }] });
  const ownRef105Shown = collectShown({ world: W_PEER, member: 'gemini', reportRefs: [{ id: 105 }] });
  const rOwnVsPeer105 = await runPeer({ ownStore: ownId105, peerStores: { claude: peerId105 }, noPathLive: new Set(['91,12,-3']), peerBaseLive: liveC1, shown: peerRef105Shown, first: { decision: 'set', goal: { do: 'store', where: C1 } } });
  const rPeerVsOwn105 = await runPeer({ ownStore: emptyGem, peerStores: { claude: peerId105 }, peerBaseLive: liveC1, shown: ownRef105Shown, first: { decision: 'set', goal: { do: 'store', where: C1 } } });
  const rPeerSelf105 = await runPeer({ ownStore: emptyGem, peerStores: { claude: peerId105 }, peerBaseLive: liveC1, shown: peerRef105Shown, first: { decision: 'set', goal: { do: 'store', where: C1 } } });
  ok(rOwnVsPeer105.turns.length === 1 && rOwnVsPeer105.h.log.groups[0].source === 'own'
    && rPeerVsOwn105.turns.length === 1 && rPeerVsOwn105.h.log.groups[0].source === 'peer'
    && rPeerSelf105.turns.length === 0 && rPeerSelf105.h?.log.not_asked === 'present',
    'Binding 2: identical numeric act id (105) is strictly isolated between own actIds and peer "claude:105" namespace');

  // Own <-> peer cross-suppression guard: carried peer ref must NOT hide own failure + own hostChain
  const rOwnNotHidden = await runPeer({
    ownStore: gemOwnChestAndFarm, peerStores: { claude: claude4 },
    noPathLive: new Set(['91,12,-3']), peerBaseLive: liveC1,
    shown: collectShown({ world: W_PEER, member: 'gemini', carriedRefs: carriedPeerChest.refs }),
    first: { decision: 'set', goal: { do: 'store', where: C1 } },
  });
  ok(rOwnNotHidden.turns.length === 1 && rOwnNotHidden.h.log.groups[0].source === 'own' && rOwnNotHidden.h.facts.includes('옆 상자 쓰렴'),
    'carried peer ref does NOT suppress own failure or own hostChain');

  // Peer farm 2-tile carry -> 1 tile cleared -> still present; new 3rd tile added -> re-asks
  const claude2Tiles = mkStore(peerFarmGmEvs(100, { tiles: [[15, -6, 'CrystalGround'], [16, -6, 'CrystalGround']] }), 'claude');
  const live2Tiles = pbl({ claude: { farmGm: [[15, -6, 'HeartBerrySeed', 0], [16, -6, 'HeartBerrySeed', 0]] } });
  const frFarmCarry = createFailRecheck({ logsDir: null, now: () => 500_000 });
  await runPeer({ fr: frFarmCarry, ownStore: emptyGem, peerStores: { claude: claude2Tiles }, peerBaseLive: live2Tiles, deadlineMs: 1, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } });
  const carried2Tiles = frFarmCarry.takeCarried(`${W_PEER}/gemini`, { peerBaseLive: live2Tiles, ctx: { store: emptyGem }, getPeerStores: () => new Map([['claude', claude2Tiles]]) });
  const r1Left = await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeGm }, peerBaseLive: liveGm, shown: collectShown({ world: W_PEER, member: 'gemini', carriedRefs: carried2Tiles.refs }), first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } });
  const claude3Tiles = mkStore(peerFarmGmEvs(100, { tiles: [[15, -6, 'CrystalGround'], [16, -6, 'CrystalGround'], [17, -6, 'CrystalGround']] }), 'claude');
  const live3Tiles = pbl({ claude: { farmGm: [[15, -6, 'HeartBerrySeed', 0], [16, -6, 'HeartBerrySeed', 0], [17, -6, 'HeartBerrySeed', 0]] } });
  const r3rdAdded = await runPeer({ ownStore: emptyGem, peerStores: { claude: claude3Tiles }, peerBaseLive: live3Tiles, shown: collectShown({ world: W_PEER, member: 'gemini', carriedRefs: carried2Tiles.refs }), first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } });
  ok(r1Left.h?.log.not_asked === 'present' && r3rdAdded.turns.length === 1,
    'peer farm structured tile-level refs: 1 remaining tile stays present, new 3rd unseen tile triggers 1 re-ask');

  // Binding 3 (M-1): Stale peer carry discards BOTH text AND refs on peer leave, team success, or partial narrowing (zero phantom refs!)
  const frStale1 = createFailRecheck({ logsDir: null, now: () => 500_000 });
  await runPeer({ fr: frStale1, ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveC1, deadlineMs: 1, first: { decision: 'set', goal: { do: 'store', where: C1 } } });
  const afterLeave = frStale1.takeCarried(`${W_PEER}/gemini`, { peerBaseLive: pbl({}), ctx: { store: emptyGem }, getPeerStores: () => new Map([['claude', claude4]]) });
  const frStale2 = createFailRecheck({ logsDir: null, now: () => 500_000 });
  await runPeer({ fr: frStale2, ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveC1, deadlineMs: 1, first: { decision: 'set', goal: { do: 'store', where: C1 } } });
  const afterTeamOk = frStale2.takeCarried(`${W_PEER}/gemini`, { peerBaseLive: liveC1, ctx: { store: emptyGem }, getPeerStores: () => new Map([['claude', claude4], ['gpt', gptAfterStart]]) });
  const frPartial = createFailRecheck({ logsDir: null, now: () => 500_000 });
  await runPeer({ fr: frPartial, ownStore: emptyGem, peerStores: { claude: claude2Tiles }, peerBaseLive: live2Tiles, deadlineMs: 1, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } });
  const narrowedCarry = frPartial.takeCarried(`${W_PEER}/gemini`, { peerBaseLive: liveGm, ctx: { store: emptyGem }, getPeerStores: () => new Map([['claude', claude2Tiles]]) });
  const rDroppedTileReappears = await runPeer({
    ownStore: emptyGem, peerStores: { claude: claude2Tiles }, peerBaseLive: live2Tiles,
    shown: collectShown({ world: W_PEER, member: 'gemini', carriedRefs: narrowedCarry.refs }),
    first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'tile:16,-6' } },
  });
  ok(afterLeave.text === '' && afterLeave.refs.length === 0
    && afterTeamOk.text === '' && afterTeamOk.refs.length === 0
    && narrowedCarry.text.includes('(15,-6)') && !narrowedCarry.text.includes('(16,-6)')
    && narrowedCarry.refs.length === 1 && narrowedCarry.refs[0].tiles.length === 1
    && narrowedCarry.refs[0].tiles[0][0] === 15 && narrowedCarry.refs[0].tiles[0][1] === -6
    && rDroppedTileReappears.turns.length === 1,
    'Binding 3: takeCarried discards stale peer refs on leave/team-ok and trims narrowed farm refs so dropped tile (16,-6) has no phantom ref');

  // factsText splits own & peer headers on the same farm step
  const sharedStep = { i: 0, do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' };
  const splitTxt = factsText([
    { source: 'own', step: sharedStep, act: 'farm.plant', item: 'HeartBerrySeed', where: 'farm', tiles: [[16, -6, 'CrystalGround']], fails: [{ row: { act: 'farm.plant', t: 100, target: { type: 'area', name: '공용 밭', where: 'farm' }, why: '범위 안 심을 빈 칸 0' }, changed: [], unknownMore: 0 }], chain: { fixed: null, open: [], doneElse: null } },
    { source: 'peer', peerMember: 'claude', peerName: 'Claude', reasonKind: 'gm', step: sharedStep, act: 'farm.plant', item: 'HeartBerrySeed', where: 'farm', tiles: [[15, -6, 'CrystalGround']], fails: [{ row: { act: 'farm.plant', t: 100, state: {} }, changed: [], unknownMore: 0 }], chain: { fixed: null, open: [], doneElse: null } },
  ], { store: emptyGem, nowSec: 500 });
  ok(splitTxt.includes('지난 실패 사실 — 앞선 답의 단계') && splitTxt.includes('지난 동료 실패 사실(기지 안 참고 — 네 경험이 아니며 위치·도구에 따라 다를 수 있음)'),
    'factsText separates own and peer headers when both match the same farm step');

  // (7) Fallback when peerBaseLive is missing/null/empty preserves own recheck
  for (const pb of [undefined, null, pbl({})]) {
    const rOwnOk = await runPeer({ ownStore: gemOwnChestAndFarm, peerStores: { claude: claude4 }, noPathLive: new Set(['91,12,-3']), peerBaseLive: pb, first: { decision: 'set', goal: { do: 'store', where: C1 } } });
    ok(rOwnOk.turns.length === 1 && rOwnOk.h.log.groups[0].source === 'own', 'own recheck stays intact when peerBaseLive is ' + JSON.stringify(pb));
  }

  // (8) Peer farm 4+ tiles carry renders all coordinates so present matches without extra re-asks
  {
    const tiles5 = [[15, -6, 'CrystalGround'], [16, -6, 'CrystalGround'], [17, -6, 'CrystalGround'], [18, -6, 'CrystalGround'], [19, -6, 'CrystalGround']];
    const tiles4 = tiles5.slice(0, 4);
    const tiles6 = [...tiles5, [20, -6, 'CrystalGround']];
    const plots6 = tiles6.map(([x, y]) => [x, y]);
    const gem6 = mkStore([], 'gemini', plots6);
    const cl5 = mkStore(peerFarmGmEvs(100, { tiles: tiles5 }), 'claude');
    const cl4 = mkStore(peerFarmGmEvs(100, { tiles: tiles4 }), 'claude');
    const cl6 = mkStore(peerFarmGmEvs(100, { tiles: tiles6 }), 'claude');
    const live5 = pbl({ claude: { farmGm: tiles5.map(([x, y]) => [x, y, 'HeartBerrySeed', 0]) } });
    const live4 = pbl({ claude: { farmGm: tiles4.map(([x, y]) => [x, y, 'HeartBerrySeed', 0]) } });
    const live6 = pbl({ claude: { farmGm: tiles6.map(([x, y]) => [x, y, 'HeartBerrySeed', 0]) } });
    const farmPlant = { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } };

    const fr5 = createFailRecheck({ logsDir: null, now: () => 500_000 });
    await runPeer({ fr: fr5, ownStore: gem6, peerStores: { claude: cl5 }, peerBaseLive: live5, deadlineMs: 1, first: farmPlant });
    const carried5 = fr5.takeCarried(`${W_PEER}/gemini`, { peerBaseLive: live5, ctx: { store: gem6 }, getPeerStores: () => new Map([['claude', cl5]]) });
    const r5Same = await runPeer({ ownStore: gem6, peerStores: { claude: cl5 }, peerBaseLive: live5, shown: collectShown({ world: W_PEER, member: 'gemini', carriedRefs: carried5.refs }), first: farmPlant });
    ok(tiles5.every(([x, y]) => carried5.text.includes(`(${x},${y})`)) && !carried5.text.includes('외 ')
      && r5Same.h?.log.not_asked === 'present' && r5Same.turns.length === 0,
      'peer farm 5-tile carry renders all 5 coords and suppresses next-turn re-ask via structured refs');

    const fr5to4 = createFailRecheck({ logsDir: null, now: () => 500_000 });
    await runPeer({ fr: fr5to4, ownStore: gem6, peerStores: { claude: cl5 }, peerBaseLive: live5, deadlineMs: 1, first: farmPlant });
    const carried4 = fr5to4.takeCarried(`${W_PEER}/gemini`, { peerBaseLive: live4, ctx: { store: gem6 }, getPeerStores: () => new Map([['claude', cl5]]) });
    const r4Left = await runPeer({ ownStore: gem6, peerStores: { claude: cl4 }, peerBaseLive: live4, shown: collectShown({ world: W_PEER, member: 'gemini', carriedRefs: carried4.refs }), first: farmPlant });
    const r6Added = await runPeer({ ownStore: gem6, peerStores: { claude: cl6 }, peerBaseLive: live6, shown: collectShown({ world: W_PEER, member: 'gemini', carriedRefs: carried5.refs }), first: farmPlant });
    ok(tiles4.every(([x, y]) => carried4.text.includes(`(${x},${y})`)) && !carried4.text.includes('(19,-6)')
      && r4Left.h?.log.not_asked === 'present' && r4Left.turns.length === 0
      && r6Added.turns.length === 1,
      'peer farm narrowed 4-tile carry stays present (0 re-asks) while adding a 6th unseen tile triggers 1 re-ask');
  }

  // (9) Protocol-invalid first answers never trigger re-ask, never carry, and never mutate original answer
  {
    const badFirsts = [
      { label: 'plan:[] + goal', ans: { decision: 'set', plan: [], goal: { do: 'store', where: C1 } } },
      { label: 'plan:[invalid take, valid store]', ans: { decision: 'set', plan: [{ do: 'take', where: C1 }, { do: 'store', where: C1 }] } },
      { label: 'say:123', ans: { decision: 'set', goal: { do: 'store', where: C1 }, say: 123 } },
      { label: 'maintain salvage item:"null#v0"', ans: { decision: 'set', goal: { do: 'maintain', mode: 'salvage', item: 'null#v0', slot: 0, where: M1 } } },
    ];
    for (const { label, ans } of badFirsts) {
      const frBad = createFailRecheck({ logsDir: null, now: () => 500_000 });
      const orig = JSON.stringify(ans);
      const r = await runPeer({ fr: frBad, ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveAll, first: ans, deadlineMs: 1 });
      const carriedAfter = frBad.carried(`${W_PEER}/gemini`, { peerBaseLive: liveAll, ctx: { store: emptyGem }, getPeerStores: () => new Map([['claude', claude4]]) });
      ok(r.h === null && r.turns.length === 0 && carriedAfter === '' && JSON.stringify(r.loop.answer) === orig,
        `protocol-invalid first answer (${label}) triggers 0 re-asks, 0 carries, and leaves answer untouched`);
    }
    const keptIdx = answerSteps({ decision: 'set', plan: [
      { do: 'store', where: C1 },
      { do: 'maintain', mode: 'salvage', item: 'null#v0', slot: 0, where: M1 },
      { do: 'store', where: C2 },
    ] });
    ok(keptIdx.length === 2 && keptIdx[0].i === 0 && keptIdx[1].i === 2,
      'answerSteps skips normalized-empty maintain salvage while preserving original step indices');
  }

  // (10) Peer carry preserves per-row peerId, same-second own ordering, latest-row re-render, multi-base switch, and farm latest reselection
  {
    // (a) Different peer sharing identical wayId must not keep another peer's cleared carry alive
    const frWayId = createFailRecheck({ logsDir: null, now: () => 500_000 });
    await runPeer({ fr: frWayId, ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveC1, deadlineMs: 1, first: { decision: 'set', goal: { do: 'store', where: C1 } } });
    const otherPeerSameWay = pbl({ gpt: { noPath: ['51,12,-3'] } });
    const cCrossWay = frWayId.carried(`${W_PEER}/gemini`, { peerBaseLive: otherPeerSameWay, ctx: { store: emptyGem }, getPeerStores: () => new Map([['claude', claude4]]) });
    ok(cCrossWay === '', 'carry discards claude wayId 51 when only gpt holds wayId 51');

    // (b) Latest row #52 cleared while older row #51 survives -> re-renders #51 text (not stale #52)
    const frLatestCleared = createFailRecheck({ logsDir: null, now: () => 500_000 });
    const clTwo = mkStore([
      ...peerAccessEvs('pch.old', 130, { act: 'take', key: 'take:CopperOre', item: 'CopperOre', where: C1, tile: [12, -3], wayId: 51, why: '지목 상자 접근: 아는 길 없음', targetType: 'chest', targetName: 'chest' }),
      ...peerAccessEvs('pch.new', 230, { act: 'store', key: 'store:Wood', item: 'Wood', where: C1, tile: [12, -3], wayId: 52, why: '지목 상자 접근: 길 못 찾음', targetType: 'chest', targetName: 'chest' }),
    ], 'claude');
    await runPeer({ fr: frLatestCleared, ownStore: emptyGem, peerStores: { claude: clTwo }, peerBaseLive: pbl({ claude: { noPath: ['51,12,-3', '52,12,-3'] } }), deadlineMs: 1, first: { decision: 'set', goal: { do: 'store', where: C1 } } });
    const cOldRebuilt = frLatestCleared.carried(`${W_PEER}/gemini`, { peerBaseLive: pbl({ claude: { noPath: ['51,12,-3'] } }), ctx: { store: emptyGem }, getPeerStores: () => new Map([['claude', clTwo]]) });
    ok(cOldRebuilt.includes('상자 꺼내기 CopperOre(chest:12,-3)') && !cOldRebuilt.includes('상자 넣기 Wood'),
      'carry re-renders surviving older row #51 after latest row #52 is cleared');

    // (c) Same-second (t0 == row.t) subsequent success in same peer's store clears carried access & farm entries
    const frSameSec = createFailRecheck({ logsDir: null, now: () => 500_000 });
    const clBeforeOk = mkStore(peerAccessEvs('ss.fail', 200, { act: 'take', key: 'take:CopperOre', item: 'CopperOre', where: C1, tile: [12, -3], wayId: 51, why: '지목 상자 접근: 아는 길 없음', targetType: 'chest', targetName: 'chest' }), 'claude');
    await runPeer({ fr: frSameSec, ownStore: emptyGem, peerStores: { claude: clBeforeOk }, peerBaseLive: liveC1, deadlineMs: 1, first: { decision: 'set', goal: { do: 'store', where: C1 } } });
    const clSameSecOk = mkStore([
      ...peerAccessEvs('ss.fail', 200, { act: 'take', key: 'take:CopperOre', item: 'CopperOre', where: C1, tile: [12, -3], wayId: 51, why: '지목 상자 접근: 아는 길 없음', targetType: 'chest', targetName: 'chest' }),
      gsT('ss.ok', 'store:Wood', 200),
      geT('ss.ok', 'store:Wood', 200, 200, 'completed', { acts: [{ act: 'store', item: 'Wood', where: C1, ok: 1 }] }),
    ], 'claude');
    const cSameSec = frSameSec.carried(`${W_PEER}/gemini`, { peerBaseLive: liveC1, ctx: { store: emptyGem }, getPeerStores: () => new Map([['claude', clSameSecOk]]) });
    ok(cSameSec === '', 'carry clears peer entry when same peer succeeds in a subsequent run at the exact same second (t0 == row.t)');

    // (d) Multi-base switch right before next turn discards previous base's farm carry
    const frBaseSwitch = createFailRecheck({ logsDir: null, now: () => 500_000 });
    await runPeer({ fr: frBaseSwitch, ownStore: emptyGem, peerStores: { claude: claudeGm }, peerBaseLive: liveGm, deadlineMs: 1, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } });
    const liveSwitched = pbl({ claude: { farmGm: [[15, -6, 'HeartBerrySeed', 0]] } }, 1);
    const cSwitched = frBaseSwitch.takeCarried(`${W_PEER}/gemini`, { peerBaseLive: liveSwitched, ctx: { store: emptyGem }, getPeerStores: () => new Map([['claude', claudeGm]]) });
    ok(cSwitched.text === '' && cSwitched.refs.length === 0, 'carry discards base-0 farm entry and its refs immediately after switching to activeBase=1');

    // (e) Partial farm narrowing reselects surviving tile's row timestamp and seedGrounds
    const clTwoRowsFarm = mkStore([
      gsT('fr.1', 'farm:HeartBerrySeed', 95, { mode: 'plant', where: 'farm' }),
      actT('fr.1', 100, { act: 'farm.plant', key: 'farm:HeartBerrySeed', item: 'HeartBerrySeed', step_item: 'HeartBerrySeed', res: 'fail', target: { type: 'area', name: '공용 밭', where: 'farm' }, tile: [15, -6], state: { cut_tiles: [[15, -6, 'CrystalGround']], seed_grounds: ['Dirt'] }, why: '범위 안 심을 빈 칸 0', why_code: 'area_done' }),
      geT('fr.1', 'farm:HeartBerrySeed', 95, 105, 'blocked', { mode: 'plant', where: 'farm' }),
      gsT('fr.2', 'farm:HeartBerrySeed', 395, { mode: 'plant', where: 'farm' }),
      actT('fr.2', 400, { act: 'farm.plant', key: 'farm:HeartBerrySeed', item: 'HeartBerrySeed', step_item: 'HeartBerrySeed', res: 'fail', target: { type: 'area', name: '공용 밭', where: 'farm' }, tile: [16, -6], state: { cut_tiles: [[16, -6, 'CrystalGround']], seed_grounds: ['Mold'] }, why: '범위 안 심을 빈 칸 0', why_code: 'area_done' }),
      geT('fr.2', 'farm:HeartBerrySeed', 395, 405, 'blocked', { mode: 'plant', where: 'farm' }),
    ], 'claude');
    const frResel = createFailRecheck({ logsDir: null, now: () => 500_000 });
    await runPeer({ fr: frResel, ownStore: emptyGem, peerStores: { claude: clTwoRowsFarm }, peerBaseLive: live2Tiles, deadlineMs: 1, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } } });
    const cResel = frResel.carried(`${W_PEER}/gemini`, { peerBaseLive: liveGm, ctx: { store: emptyGem }, getPeerStores: () => new Map([['claude', clTwoRowsFarm]]) });
    ok(cResel.includes('(15,-6)') && cResel.includes('자라는 땅: Dirt') && !cResel.includes('Mold') && cResel.includes('7분 전') && !cResel.includes('2분 전'),
      'narrowed peer farm carry reselects surviving tile row timestamp and seedGrounds', cResel);

    // (f) Multi-peer merged carry switches peerName and text to surviving peer when newer peer is cleared
    const frMultiPeer = createFailRecheck({ logsDir: null, now: () => 500_000 });
    await runPeer({ fr: frMultiPeer, ownStore: emptyGem, peerStores: { claude: claude4, gpt: gptNewerChest }, peerBaseLive: liveBothPeers, deadlineMs: 1, first: { decision: 'set', goal: { do: 'store', where: C1 } } });
    const cMultiFallback = frMultiPeer.carried(`${W_PEER}/gemini`, { peerBaseLive: liveC1, ctx: { store: emptyGem }, getPeerStores: () => new Map([['claude', claude4], ['gpt', gptNewerChest]]) });
    ok(cMultiFallback.includes('[Claude, ') && cMultiFallback.includes('CopperOre') && !cMultiFallback.includes('[ChatGPT, ') && !cMultiFallback.includes('IronOre'),
      'merged multi-peer carry re-renders surviving older peer (Claude) when newer peer (ChatGPT) is cleared', cMultiFallback);
  }

  // (11) Designated peer farm steps (tile:15,-6 vs tile:16,-6) never collide, report JSON cross-field false positive blocked, and inWhere matches +signed coords
  {
    const twoTilePlan = { decision: 'set', plan: [
      { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'tile:15,-6' },
      { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'tile:16,-6' },
    ] };
    const rBothUnseen = await runPeer({ ownStore: emptyGem, peerStores: { claude: claude2Tiles }, peerBaseLive: live2Tiles, first: twoTilePlan });
    const cl2ActId = claude2Tiles.rows().find(r => r.kind === 'act' && r.act === 'farm.plant').id;
    const rOneSeen = await runPeer({ ownStore: emptyGem, peerStores: { claude: claude2Tiles }, peerBaseLive: live2Tiles,
      shown: collectShown({ world: W_PEER, member: 'gemini', carriedRefs: [{ peer: 'claude', id: cl2ActId, tiles: [[15, -6]], world: W_PEER, member: 'gemini' }] }), first: twoTilePlan });
    ok(rBothUnseen.h?.log.asked_groups.length === 2 && rBothUnseen.h.facts.includes('(15,-6)') && rBothUnseen.h.facts.includes('(16,-6)')
      && rOneSeen.h?.log.present === 1 && rOneSeen.h.log.asked_groups.length === 1 && rOneSeen.h.facts.includes('(16,-6)') && !rOneSeen.h.facts.includes('(15,-6)'),
      'designated peer farm steps keep distinct identity when both unseen or when only one tile is present');

    const jsonTrap = JSON.stringify({
      me: { tile: '15,-6' },
      chat: ['(99,99) 옆에 설 칸 없음 — CrystalGround HeartBerrySeed 심지 못함'],
      last_decision: 'HeartBerrySeed CrystalGround 심지 못함 (14,-5) 옆에 설 칸 없음',
    });
    const rGmNotTrapped = await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeGm }, peerBaseLive: liveGm, baseTurn: jsonTrap, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'tile:15,-6' } } });
    const rNsNotTrapped = await runPeer({ ownStore: emptyGem, peerStores: { claude: claudeNs }, peerBaseLive: pbl({ claude: { farmNs: [[14, -5, 0]] } }), baseTurn: jsonTrap, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'tile:14,-5' } } });
    ok(rGmNotTrapped.turns.length === 1 && rNsNotTrapped.turns.length === 1,
      'peerFarmPresent ignores unrelated report JSON fields (me.tile, chat, last_decision)');

    ok(inWhere(15, -6, 'tile:+15,-6', null) && inWhere(15, -6, 'rect:+14,-7,+16,-5', null)
      && !inWhere(15, -6, 'tile:+2147483648,-6', null),
      'inWhere supports leading + integer coordinates and int32 bounds matching AILifeTree');
  }

  // (12) resultHostChain restores LIMITS.perStep (2) cap on own farm ended reports
  {
    const mkEndedFarm = (idx, t, words) => [
      gsT(`rh.${idx}`, 'farm:SeedA', t, { mode: 'plant', where: `tile:${idx},0` }),
      actT(`rh.${idx}`, t + 1, {
        act: 'farm.plant', key: 'farm:SeedA', item: 'SeedA', step_item: 'SeedA', res: 'fail',
        target: { type: 'area', name: `tile:${idx},0`, where: `tile:${idx},0` }, tile: [idx, 0],
        state: { cut_tiles: [[idx, 0, 'CrystalGround']] }, why: '범위 안 심을 빈 칸 0', why_code: 'area_done',
      }),
      geT(`rh.${idx}`, 'farm:SeedA', t, t + 2, 'blocked', { mode: 'plant', where: `tile:${idx},0` }),
      { kind: 'chat', sess: 's1', src: 'host', t: t + 3, d: { from: 'Lu', role: 'host', to: ['Claude'], text: words } },
      { kind: 'order', sess: 's1', src: 'game', t: t + 4, d: { text: words, now: '따름', report: 10 + idx } },
      gsT(`rhfix.${idx}`, 'farm:SeedA', t + 5, { source: `llm:claude#${10 + idx}`, mode: 'plant', where: 'tile:99,99' }),
      { kind: 'plan_result', sess: 's1', src: 'game', t: t + 6, d: { report: 10 + idx, result: 'accepted', decision: 'set', goal: 'farm SeedA 5 tile:99,99 mode=plant' } },
      geT(`rhfix.${idx}`, 'farm:SeedA', t + 5, t + 7, 'completed', { mode: 'plant', where: 'tile:99,99', acts: [{ act: 'farm.plant', item: 'SeedA', where: 'tile:99,99', ok: 1, tiles: [[99, 99]] }] }),
    ];
    const st3 = mkStore([
      ...mkEndedFarm(0, 100, '첫째 호스트 말'),
      ...mkEndedFarm(1, 200, '둘째 호스트 말'),
      ...mkEndedFarm(2, 300, '셋째 호스트 말'),
    ], 'claude', [[0, 0], [1, 0], [2, 0]]);
    const rhOut = resultHostChain({
      store: st3,
      report: { wake: { trigger: 'goal_stalled' }, timeline: [{ kind: 'step_end', ago_s: 0, step: 'farm SeedA farm mode=plant', outcome: 'blocked', basis: '범위 안 심을 빈 칸 0' }] },
      goalFacts: goalFacts({ last: { do: 'farm', item: 'SeedA', mode: 'plant', where: 'farm', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: false, items: [] } }),
      nowSec: 500, hostName: 'Lu',
    });
    ok(rhOut.includes('셋째 호스트 말') && rhOut.includes('둘째 호스트 말') && !rhOut.includes('첫째 호스트 말'),
      'resultHostChain caps farm groups at LIMITS.perStep (2) in latest-first order', rhOut);
  }

  // (13) Structured own vs peer namespace isolation on farm group (replaces legacy text prefix stripping)
  {
    const ownFarmGroup = failGroups(gemOwnChestAndFarm, answerSteps({ goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' } }), { plots: plotSet([{ x: 15, y: -6 }, { x: 16, y: -6 }, { x: 14, y: -5 }]) })[0];
    const ownFarmId = ownFarmGroup.fails.at(-1).row.id;
    const shownOwn = collectShown({ world: W_PEER, member: 'gemini', frontRefs: [{ id: ownFarmId }] });
    const shownPeerSameId = collectShown({ world: W_PEER, member: 'gemini', carriedRefs: [{ peer: 'claude', id: ownFarmId, tiles: [[15, -6]], world: W_PEER, member: 'gemini' }] });
    ok(isGroupShown(shownOwn, ownFarmGroup, { world: W_PEER, member: 'gemini' })
      && !isGroupShown(shownPeerSameId, ownFarmGroup, { world: W_PEER, member: 'gemini' }),
      'own farm group matches own numeric ref and rejects peer ref with identical numeric ID');
  }

  // (14) carried() exception isolation: peer-only returns '', mixed returns ownFullText without throwing
  {
    const frExPeer = createFailRecheck({ logsDir: null, now: () => 500_000 });
    await runPeer({ fr: frExPeer, ownStore: emptyGem, peerStores: { claude: claude4 }, peerBaseLive: liveC1, deadlineMs: 1, first: { decision: 'set', goal: { do: 'store', where: C1 } } });
    const outPeerEx = frExPeer.carried(`${W_PEER}/gemini`, { peerBaseLive: liveC1, ctx: { store: emptyGem }, getPeerStores: () => { throw new Error('disk fail'); } });

    const frExMix = createFailRecheck({ logsDir: null, now: () => 500_000 });
    await runPeer({
      fr: frExMix, ownStore: gemOwnChestAndFarm, peerStores: { claude: claude4 },
      noPathLive: new Set(['91,12,-3']), peerBaseLive: liveAll, deadlineMs: 1,
      first: { decision: 'set', plan: [{ do: 'store', where: C1 }, { do: 'maintain', mode: 'repair', all: true, where: M1 }] },
    });
    const outMixEx = frExMix.carried(`${W_PEER}/gemini`, { peerBaseLive: liveAll, ctx: { store: gemOwnChestAndFarm }, getPeerStores: () => { throw new Error('corrupt peer'); } });
    ok(outPeerEx === '' && outMixEx.includes('상자 꺼내기 CopperOre(chest:12,-3)') && !outMixEx.includes('지난 동료 실패 사실'),
      'carried() catches peer revalidation errors and falls back to ownFullText without throwing');
  }

  // (15) Short-circuit skips getPeerStores when steps do not intersect peerBaseLive or when own unseen hits LIMITS.perDecision (3)
  {
    const runSpy = async ({ ownStore, peerBaseLive, first, noPathLive = null, shown = null }) => {
      let calls = 0;
      const inst = createFailRecheck({ logsDir: null, now: () => 500_000 });
      const loop = { answer: structuredClone(first), calls: [], rounds: [] };
      const h = await inst.run({
        loop, baseTurn: 'report', shown, recvAt: 500_000, deadlineMs: 60000, p90Sec: 10,
        member: 'gemini', world: W_PEER, key: `${W_PEER}/gemini`,
        ctx: { store: ownStore, recvAt: 500_000 },
        noPathLive, peerBaseLive, memberNames: NAMES,
        getPeerStores: () => { calls++; return new Map([['claude', claude4]]); },
        chat: async () => ({ ok: true, ms: 5, text: JSON.stringify(first) }),
      });
      return { calls, h };
    };
    const noHitChest = await runSpy({ ownStore: emptyGem, peerBaseLive: liveC1, first: { decision: 'set', goal: { do: 'store', where: C2 } } });
    const noHitFarm = await runSpy({ ownStore: emptyGem, peerBaseLive: liveGm, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'tile:99,99' } } });
    const own3Store = mkStore([
      ...peerAccessEvs('o1', 100, { act: 'take', key: 'take:CopperOre', item: 'CopperOre', where: C1, tile: [12, -3], wayId: 91, why: '지목 상자 접근: 아는 길 없음', targetType: 'chest', targetName: 'chest' }),
      ...peerAccessEvs('o2', 110, { act: 'take', key: 'take:TinOre', item: 'TinOre', where: C2, tile: [30, -3], wayId: 92, why: '지목 상자 접근: 아는 길 없음', targetType: 'chest', targetName: 'chest' }),
      ...peerAccessEvs('o3', 120, { act: 'maintain.repair', key: 'maintain', item: '', where: M1, tile: [8, -2], wayId: 93, why: '정비 시설 접근: 아는 길 없음', targetName: 'SalvageAndRepairStation' }),
    ], 'gemini');
    const own3Plan = { decision: 'set', plan: [
      { do: 'store', where: C1 }, { do: 'store', where: C2 },
      { do: 'maintain', mode: 'repair', all: true, where: M1 },
      { do: 'smelt', mode: 'put', item: 'CopperOre', count: 5, where: F1 },
    ] };
    const own3NoPeer = await runSpy({ ownStore: own3Store, noPathLive: new Set(['91,12,-3', '92,30,-3', '93,8,-2']), peerBaseLive: liveAll, first: own3Plan });
    const own3OnePresent = await runSpy({ ownStore: own3Store, noPathLive: new Set(['91,12,-3', '92,30,-3', '93,8,-2']), peerBaseLive: liveAll, first: own3Plan, shown: collectShown({ world: W_PEER, member: 'gemini', reportNoWayChests: ['chest:12,-3'] }) });
    ok(noHitChest.calls === 0 && noHitFarm.calls === 0 && own3NoPeer.calls === 0 && own3OnePresent.calls === 1,
      `short-circuit getPeerStores calls: non-intersect chest=${noHitChest.calls}, farm=${noHitFarm.calls}, own3=${own3NoPeer.calls}, own2Unseen=${own3OnePresent.calls}`);
  }

  // (16) Boundary alignment: farm.fill NoStand guard, itemless peer plant seed bucketing, and discriminating decision-wide ownFarmTiles
  {
    // (a) farm.fill does not match NoStand
    const clFillNs = mkStore(peerFarmNsEvs(100, { mode: 'fill', item: '', tile: [14, -5] }), 'claude');
    let fillPeerCalls = 0;
    const instFill = createFailRecheck({ logsDir: null, now: () => 500_000 });
    const hFill = await instFill.run({
      loop: { answer: { decision: 'set', goal: { do: 'farm', mode: 'fill', where: 'tile:14,-5' } }, calls: [], rounds: [] },
      baseTurn: 'report', recvAt: 500_000, deadlineMs: 60000, p90Sec: 10,
      member: 'gemini', world: W_PEER, key: `${W_PEER}/gemini`,
      ctx: { store: emptyGem, recvAt: 500_000 },
      peerBaseLive: pbl({ claude: { farmNs: [[14, -5, 0]] } }), memberNames: NAMES,
      getPeerStores: () => { fillPeerCalls++; return new Map([['claude', clFillNs]]); },
      chat: async () => ({ ok: true, ms: 5, text: '{"decision":"hold","why":"x"}' }),
    });
    ok(hFill === null && fillPeerCalls === 0, 'farm.fill is excluded from peer NoStand matching and short-circuits getPeerStores');

    // (b) Item-omitted peer farm.plant separates distinct seeds into separate buckets
    const clMixedSeeds = mkStore([
      gsT('ms.1', 'farm', 95, { mode: 'plant', where: 'farm' }),
      actT('ms.1', 100, { act: 'farm.plant', key: 'farm', item: 'HeartBerrySeed', step_item: '', res: 'fail', target: { type: 'area', name: '공용 밭', where: 'farm' }, tile: [15, -6], state: { cut_tiles: [[15, -6, 'CrystalGround']], seed_grounds: ['Dirt'] }, why: '범위 안 심을 빈 칸 0', why_code: 'area_done' }),
      geT('ms.1', 'farm', 95, 105, 'blocked', { mode: 'plant', where: 'farm' }),
      gsT('ms.2', 'farm', 195, { mode: 'plant', where: 'farm' }),
      actT('ms.2', 200, { act: 'farm.plant', key: 'farm', item: 'BombPepperSeed', step_item: '', res: 'fail', target: { type: 'area', name: '공용 밭', where: 'farm' }, tile: [16, -6], state: { cut_tiles: [[16, -6, 'MoldGround']], seed_grounds: ['Turf'] }, why: '범위 안 심을 빈 칸 0', why_code: 'area_done' }),
      geT('ms.2', 'farm', 195, 205, 'blocked', { mode: 'plant', where: 'farm' }),
    ], 'claude');
    const liveMixedSeeds = pbl({ claude: { farmGm: [[15, -6, 'HeartBerrySeed', 0], [16, -6, 'BombPepperSeed', 0]] } });
    const frMixedSeeds = createFailRecheck({ logsDir: null, now: () => 500_000 });
    const rMixedSeeds = await runPeer({ fr: frMixedSeeds, ownStore: emptyGem, peerStores: { claude: clMixedSeeds }, peerBaseLive: liveMixedSeeds, deadlineMs: 1, first: { decision: 'set', goal: { do: 'farm', mode: 'plant', where: 'farm' } } });
    const carriedMixed = frMixedSeeds.carried(`${W_PEER}/gemini`, { peerBaseLive: pbl({ claude: { farmGm: [[15, -6, 'HeartBerrySeed', 0]] } }), ctx: { store: emptyGem }, getPeerStores: () => new Map([['claude', clMixedSeeds]]) });
    ok(rMixedSeeds.h?.log.asked_groups.length === 2
      && rMixedSeeds.h.log.asked_groups.includes('peer|claude|farm.plant|HeartBerrySeed|gm')
      && rMixedSeeds.h.log.asked_groups.includes('peer|claude|farm.plant|BombPepperSeed|gm')
      && carriedMixed.includes('HeartBerrySeed') && !carriedMixed.includes('BombPepperSeed'),
      'itemless peer plant separates distinct seeds into independent buckets and revalidates per seed');

    // (c) Discriminating decision-wide ownFarmTiles test: distinct steps tile:15,-6 + farm
    const gemOnly15 = mkStore(peerFarmGmEvs(90, { run: 'own.15', where: 'tile:15,-6', tiles: [[15, -6, 'CrystalGround']] }), 'gemini', [[15, -6], [16, -6]]);
    const rDecisionWide = await runPeer({
      ownStore: gemOnly15, peerStores: { claude: claude2Tiles }, peerBaseLive: live2Tiles,
      first: { decision: 'set', plan: [
        { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'tile:15,-6' },
        { do: 'farm', mode: 'plant', item: 'HeartBerrySeed', where: 'farm' },
      ] },
    });
    const peerAsked = rDecisionWide.h?.log.groups.filter((g) => g.source === 'peer');
    ok(peerAsked?.length === 1 && peerAsked[0].step === 1 && peerAsked[0].tiles === 1
      && rDecisionWide.h.facts.includes('(16,-6)') && !rDecisionWide.h.facts.includes('공용 밭 (15,-6)'),
      'decision-wide ownFarmTiles suppresses tile (15,-6) from step 0 on later farm step 1 while keeping peer tile (16,-6)', rDecisionWide.h?.facts);
  }
}

fs.rmSync(TMP, { recursive: true, force: true });
console.log(fails ? `FAIL-RECHECK CHECKS FAILED ${fails} of ${checks}` : `FAIL-RECHECK CHECKS OK (${checks})`);
process.exit(fails ? 1 : 0);
