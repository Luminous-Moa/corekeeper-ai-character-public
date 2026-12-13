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
import { answerSteps, planSteps, sameWork, inWhere, readRecords, records, staleOf, hostChain, failGroups, plotSet, present, stripFarmTileFails, factsText, reaskText, REASK_END, keptPlace, createFailRecheck, readWayMemory, isPersistentFail, resultHostChain, when, OFF_FILE, LOG_FILE } from '../fail-recheck.mjs';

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
  ok(present(text, farm[0]), 'the facts block itself counts as present (a carried block makes the next decision not ask)');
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
    ok(gg.length === 2 && gg.every((g) => g.chain.fixed) && t.includes('땅이 맞지 않아 뺀 칸: (0,0) (1,0) (2,0), 모두 Crystal.') && t.includes('땅이 맞지 않아 뺀 칸: 위 기록과 같은 칸 2칸, 모두 Crystal.')
      && fixedLines.length === 2 && fixedLines[0].includes('→ 완료: rect:5,5,6,6에서 4칸 심음') && fixedLines[1] === '  · 바로잡아 성공으로 이어진 말: 위 기록에 적은 보고 3의 말과 같음.' && gg.every((g) => present(t, g)),
      'the same tiles and words in two groups: written once, the later group names them as the earlier (still present for both)', t);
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

console.log('6. already in the prompt');
{
  const crystal = [[0, 0, 'Crystal'], [1, 0, 'Crystal']];
  const st = storeOf([gs('s1.1', 'farm:SeedA', { mode: 'plant', where: 'farm' }), rangeFail('s1.1', 'farm', crystal), ge('s1.1', 'farm:SeedA', 'replaced'), gs('s1.4', 'gather:Wood')]);
  const g = failGroups(st, step('plant', 'SeedA', 'farm'), { plots: FIELD })[0];
  ok(present('… 씨앗 심기 SeedA · 공용 밭: 범위 안 심을 빈 칸 0(빈 칸 7, 씨앗 가방 3, 빈 칸 7칸은 Crystal — SeedA는 Dirt에서만 자람) …', g), 'a range failure: its words\' head (numbers aside), its item and its ground in the report');
  ok(!present('범위 안 심을 빈 칸 0(빈 칸 7) SeedB Crystal', g), 'another seed\'s "심을 빈 칸 0" is not this failure');
  ok(!present('범위 안 심을 빈 칸 0 SeedA CrystalWall', g) && !present('범위 안 심을 빈 칸 0 SeedA Crystals', g), 'the ground name as a whole word (검수-2 사소-6: CrystalWall, Crystals are not Crystal)');
  ok(!present('범위 안 심을 빈 칸 0 SeedAB Crystal', g), 'the item name as a whole word');
  const tg = { fails: [{ row: { target: { type: 'tile' }, why: '눌러도 칸 상태가 바뀌지 않음', state: { tileset: 'Crystal' } }, live: [[-6, -10, 'Crystal']] }] };
  ok(present('(-6,-10) 눌러도 칸 상태가 바뀌지 않음 Crystal', tg) && present('tile:-6,-10 … 눌러도 칸 상태가 바뀌 … Crystal', tg) && present('칸 -6,-10: 눌러도 칸 상태가 바뀌지 않음(땅 Crystal)', tg), 'a tile failure: the tile in any of its three forms, the words\' first 12 letters, the ground');
  ok(!present('(-6,-100) 눌러도 칸 상태가 바뀌지 않음 Crystal', tg) && !present('(-6,-10) 눌러도 칸 상태가 바뀌지 않음 Dirt', tg), 'another tile or another ground is not it');
}

{
  const tg = { fails: [{ row: { target: { type: 'area', where: 'farm' }, act: 'farm.water', item: '', why: '물뿌리개 없음', state: {} }, live: [] }] };
  ok(present('물 주기 · 공용 밭: 물뿌리개 없음. 밭: … farm.water', tg) && !present('물 주기 · 공용 밭(farm): 범위 안 물 안 준 칸 0 farm.water', tg), 'a range failure with no tile left out: its whole words, not only the where (farm is in every farm report)');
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
async function decide({ noPathLive, first = FIRST, reply = SECOND, chatOk = true, p90 = 10, deadlineMs = 120000, aborted = () => false, fr = null, logsDir = path.join(TMP, 'logs'), baseTurn = '보고 …', ctx = caseCtx(), member = 'claude', rounds = [] } = {}) {
  fs.mkdirSync(logsDir, { recursive: true });
  fr = fr || createFailRecheck({ logsDir });
  const loop = { answer: { ...first }, last: { ok: true, text: JSON.stringify(first) }, calls: [{ ok: true, ms: 5000 }], rounds, prefetch: null };
  const turns = [];
  const chat = async (turn, sec) => { turns.push({ turn, sec }); return chatOk ? { ok: true, text: typeof reply === 'string' ? reply : JSON.stringify(reply), ms: 6000 } : { ok: false, text: '', ms: 1, detail: 'cli down' }; };
  const t0 = Date.now();
  const h = fr.on(member) ? await fr.run({ noPathLive, loop, chat, baseTurn, budget: 2, recvAt: t0, deadlineMs, p90Sec: p90, aborted, member, world: 'w0a', key: `w0a/${member}`, ctx, reportId: 20, trigger: 'action_replan', hostName: '1' }) : null;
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
  const line = JSON.parse(fs.readFileSync(path.join(logsDir, LOG_FILE), 'utf8').trim().split('\n').pop());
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
  const pre = await decide({ baseTurn: '보고: 씨앗 심기 HeartBerrySeed · 공용 밭: 범위 안 심을 빈 칸 0(빈 칸 6, 씨앗 가방 20, 빈 칸 6칸은 Crystal — HeartBerrySeed는 Dirt·Grass에서만 자람)' });
  ok(pre.h && pre.turns.length === 0 && pre.h.done(true).not_asked === 'present', 'the fact already in this prompt (the report\'s stop words): not asked, logged as present');
  const inRecall = await decide({ rounds: [{ request: [{ q: 'about', target: 'HeartBerrySeed' }], result: '[e:1021] … farm.plant HeartBerrySeed 막힘 (where farm) — 범위 안 심을 빈 칸 0 · 뺀 칸 6(Crystal)' }] });
  ok(inRecall.h && inRecall.turns.length === 0, 'the recall result of this decision (the act line) counts as in the prompt');
}

console.log('10. no time, a bad second answer, the mod gone');
{
  const fr = createFailRecheck({ logsDir: path.join(TMP, 'logs-carry') });
  const slow = await decide({ fr, p90: 70, deadlineMs: 60000 });
  ok(slow.turns.length === 0 && slow.loop.answer.goal.where === 'farm' && slow.h.done(true).not_asked === 'no_time', 'no time for one more call (lastCallSec < p90): the first answer stays');
  const carried = fr.carried('w0a/claude');
  ok(carried.startsWith('지난 판단에서 묻지 못한 지난 실패 사실') && carried.includes('바로잡아 성공으로 이어진 말') && fr.carried('w0a/claude') === '', 'the facts go to the member\'s next turn, once');
  const next = await decide({ fr, baseTurn: `보고 …\n\n${carried}` });
  ok(next.h && next.turns.length === 0 && next.h.done(true).not_asked === 'present', 'the next decision with the carried block: present, not asked again');
  let t = 0; const old = createFailRecheck({ logsDir: path.join(TMP, 'logs-ttl'), now: () => Date.now() + t });
  await decide({ fr: old, p90: 70, deadlineMs: 60000 }); t = 31 * 60000;
  ok(old.carried('w0a/claude') === '', 'a carried block older than 30 minutes is dropped');
  for (const [reply, what] of [['{"decision":"recall","recall":[{"q":"about","target":"x"}]}', 'a recall'], ['not json', 'no JSON'], ['{"decision":"set","goal":{"do":"farm","mode":"dig"}}', 'an answer the shape check refuses']]) {
    const fr2 = createFailRecheck({ logsDir: path.join(TMP, 'logs-bad') });
    const r = await decide({ fr: fr2, reply });
    const b = r.h.done(true);
    ok(r.turns.length === 1 && r.loop.answer.goal.where === 'farm' && b.reask_ok === false && b.next_turn && fr2.carried('w0a/claude').includes('지난 실패'), `${what} as the second answer: the first stays, the facts go to the next turn`);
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
  const tSup = factsText(gSup, { store: emptyEvStore, nowSec: 1_800_000_050 });
  ok(gSup.length === 2 && gSup.every((g) => g.first === -1 && g.chain.fixed === null && g.chain.open.length === 0)
    && gSup[0].tiles[0][2] === 'Crystal' && gSup.every((g) => present(tSup, g)),
    'way-memory.json standalone supplementation (0 act events): GroundMismatch + NoStand groups built cleanly, first=-1 safe, present() ok', tSup);

  // 13e. resultHostChain: attaches on blocked farm report (PlanStep.Text, standalone Korean AIGoalText, and transient failure), empty when no chain
  const cStore = caseStore();
  const rPlan = resultHostChain({
    store: cStore,
    report: { why_ended: '막힘(된 칸 0/6) · 방금 — 안 된 칸 (-6,-10)', last_ended: { text: 'farm HeartBerrySeed rect:-7,-10,-5,-10 mode=plant' } },
    goalFacts: { v: 5, now: null, last: { do: 'farm', item: 'HeartBerrySeed', mode: 'plant', slot: -1, answer_report: 0, ptr_pre: '', ptr_post: '', move_blocked: false, items: [] }, stopped: null, plan_now: null, recent_first: null, last_decision: null, plan: [], latest_order_id: 0, orders: [] },
    nowSec: 1795868209 + 3 * 86400, hostName: '1',
  });
  const rSolo = resultHostChain({
    store: cStore,
    report: { why_ended: '막힘(된 칸 0/6) · 방금', goal: { text: '밭 가꾸기(일구기·심기·물 주기·거두기) · mode=plant · item=HeartBerrySeed · where=rect:-6,-10,-5,-10' } },
    nowSec: 1795868209 + 3 * 86400, hostName: '1',
  });
  const rDone = resultHostChain({
    store: cStore,
    report: { why_ended: '완료(된 칸 6/6) · 방금', last_ended: { text: 'farm HeartBerrySeed rect:-7,-10,-5,-10 mode=plant' } },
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
    report: { why_ended: '막힘 · 방금', last_ended: { text: 'farm SeedA farm mode=plant' } },
    nowSec: 1_800_000_100, hostName: 'Lu',
  });
  ok(rPlan.includes('끝난 농사 막힘 결과와 이어진 호스트 말 사슬') && rPlan.includes('바로잡아 성공으로 이어진 말') && !rPlan.includes('[r:')
    && rSolo.includes('바로잡아 성공으로 이어진 말') && rDone === '' && rTrans.includes('바로잡아 성공으로 이어진 말'),
    'resultHostChain: attaches for PlanStep, standalone Korean AIGoalText, and transient failure; empty for completed', [rPlan, rSolo, rTrans].join('\n---\n'));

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

console.log('14. #12 cutMore overflow resolution, actText no-duplicate tail, and P2-5 stripFarmTileFails cross-pin');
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

  // 14f. P2-5 cross-pin: exact C# AIReportWorld.FarmField JSON with tile_fails stripped before present()
  const csharpFarmField = '"farm":{"plots":4,"in_view":4,"empty":2,"growing":0,"dry":0,"ripe":0,"next_ripe_s":-1,"seeds":"없음","seeds_in_chests":0,"hoe":"None","water_can":"None","water_known":0,"tile_fails":"(12,-8) 씨앗 심기 HeartBerrySeed — 땅이 씨앗과 안 맞음(Crystal 땅, 1회, 2분 전); (13,-8) 씨앗 심기 — 옆에 설 칸 없음(1회, 2분 전)"}';
  const turn0 = `이번 구간 보고(JSON):\n{"trigger":"periodic",${csharpFarmField},"events":[]}\n\n답은 JSON 하나만.`;
  const gmGroup = {
    fails: [{
      row: { act: 'farm.plant', item: 'HeartBerrySeed', target: { type: 'area', where: 'farm' }, why: '땅이 씨앗과 안 맞음(Crystal)' },
      live: [[12, -8, 'Crystal']],
    }],
  };
  const nsGroup = {
    fails: [{
      row: { act: 'farm.plant', item: '', target: { type: 'tile', where: 'tile:13,-8' }, why: '옆에 설 칸 없음', state: {} },
      live: [[13, -8, '']],
    }],
  };
  const strippedTurn0 = stripFarmTileFails(turn0);
  const wouldSuppressWithoutStrip = present(turn0, gmGroup) && present(turn0, nsGroup);
  const firesAfterStrip = !present(strippedTurn0, gmGroup) && !present(strippedTurn0, nsGroup);
  const turnWithEvent = `이번 구간 보고(JSON):\n{"trigger":"periodic",${csharpFarmField},"events":["(13,-8) 옆에 설 칸 없음"]}\n\n답은 JSON 하나만.`;
  const keepsEventPresent = present(stripFarmTileFails(turnWithEvent), nsGroup);
  ok(wouldSuppressWithoutStrip && firesAfterStrip && keepsEventPresent && !strippedTurn0.includes('tile_fails'),
    'P2-5 C# FarmField cross-pin: without strip present() suppresses both, after stripFarmTileFails both re-ask while real events stay present',
    JSON.stringify({ wouldSuppressWithoutStrip, firesAfterStrip, keepsEventPresent }));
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
  for (const [first, next, count] of [[put, put, 0], [put, take, 1], [cook, cook, 0]]) {
    const a = await pick(store, first, { deadlineMs: 1 });
    const text = a.fr.carried('w0a/claude');
    const b = await pick(store, { ...next, count: 5 }, { baseTurn: text });
    ok(!a.turns.length && a.h.log.not_asked === 'no_time' && a.h.log.asked_groups.length && text && !a.fr.carried('w0a/claude') &&
      b.turns.length === count && (count || b.h.log.not_asked === 'present'), 'carry once, operation and pair visible ' + first.do + next.mode);
  }
  const splitWhy = '가공 시설 접근\r\n\t\x00\x1f아는 길 없음';
  const splitStore = storeOf(failed(put, 'r', { why: splitWhy }));
  const deferred = await pick(splitStore, put, { deadlineMs: 1 });
  const carried = deferred.fr.carried('w0a/claude');
  const again = await pick(splitStore, put, { baseTurn: carried });
  ok(carried.includes('"가공 시설 접근 아는 길 없음"') && !again.turns.length && again.h?.log.not_asked === 'present',
    'one-line facility reason survives carry without another call');
  for (const [goal, title] of [[put, `자동 가공 넣기 — ${A}에 CopperBar 1개분 재료 넣기`],
    [take, `자동 가공 꺼내기 — ${A}에서 CopperBar 2개 꺼내기`],
    [cook, `요리하기(솥에 재료 넣기·다 된 요리 꺼내기) · mode=put · item=HeartBerry · second=BombPepper · where=${pot}`],
    [craft, `횃불(Torch) 3개 만들기 · where=${craft.where}`]]) {
    const a = await pick(store, goal, { baseTurn: JSON.stringify({ last_ended: { text: title }, why_ended: '막힘 — ' + why }) });
    ok(a.h?.log.not_asked === 'present' && !a.turns.length, 'Korean goal ' + title);
  }
  const stopped = { at: `smelt CopperBar 2 ${A} mode=put`, why: '붙잡힘 — 막힘, 까닭은 why_ended' };
  const retryWhy = '막힘 · 방금 — 선택한 시설로 가지 못함';
  const retry = storeOf([...failed(), ...failed(put, 'retry', { why_code: 'approach', why: '선택한 시설로 가지 못함', state: {} })]);
  for (const report of [
    { last_ended: { text: stopped.at }, why_ended: retryWhy },
    { goal: { text: stopped.at }, why_ended: retryWhy },
    { plan: { stopped }, why_ended: retryWhy },
    { plan: { stopped: { at: stopped.at, why: '붙잡힘 — ' + retryWhy } } },
  ]) {
    const result = await pick(retry, put, { baseTurn: JSON.stringify(report) });
    ok(!result.turns.length && result.h?.log.not_asked === 'present', 'live NoPath then ordinary approach report ' + JSON.stringify(report));
  }
  for (const [text, reason] of [[stopped.at.replace(A, B), retryWhy], [stopped.at.replace('put', 'take'), retryWhy],
    [stopped.at, '완료 — 막힘 없이 끝남']])
    ok((await pick(retry, put, { baseTurn: JSON.stringify({ goal: { text }, why_ended: reason }) })).turns.length === 1,
      'unrelated or completed report does not hide failure ' + text + reason);
  const otherPair = `cook HeartBerry 1 ${pot} mode=put second=Carrock`;
  ok((await pick(store, cook, { baseTurn: JSON.stringify({ last_ended: { text: otherPair }, why_ended: retryWhy }) })).turns.length === 1,
    'a block with another second ingredient does not hide the selected pair');
  const plainCause = JSON.stringify({ plan: { stopped }, why_ended: '가공 시설 접근 아는 길 없음' });
  ok((await pick(splitStore, put, { baseTurn: plainCause })).h?.log.not_asked === 'present', 'normalized cause matches the stopped step');
  const row = store.row(2), recall = '[e:2] 방금 ' + actText(row);
  for (const [baseTurn, n] of [[JSON.stringify({ plan: { stopped }, why_ended: why }), 0], [recall, 0], [recall.slice(0, -15), 1],
    [JSON.stringify({ plan: { stopped }, why_ended: '점유', facilities: [A], notes: why }), 1]])
    ok((await pick(store, put, { baseTurn })).turns.length === n, 'paired evidence ' + baseTurn);
  ok((await pick(store, cook, { baseTurn: '[e:8] 방금 ' + actText(store.row(8)) })).turns.length === 1, 'hidden second ingredient never counts');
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
  const x = await pick(mixed, put, { first }), y = await pick(mixed, put, { first, baseTurn: x.h.facts });
  ok(x.h.log.asked_groups.length === 3 && x.h.log.asked_groups.every(k => k.startsWith('farm.')) &&
    y.h?.log.present === 3 && y.h.log.asked_groups.length === 1 && y.h.log.asked_groups[0].startsWith('smelt.'), 'farm priority and visible slots');
}

fs.rmSync(TMP, { recursive: true, force: true });
console.log(fails ? `FAIL-RECHECK CHECKS FAILED ${fails} of ${checks}` : `FAIL-RECHECK CHECKS OK (${checks})`);
process.exit(fails ? 1 : 0);
