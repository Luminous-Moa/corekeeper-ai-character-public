// nsobs-agg.test.mjs — the tables of nsobs-agg.mjs on made-up observe lines and Player.log copies: unsent calls out,
// pre_fix apart, bins, bundles (first call's status, 10 play minutes from the first call: review F9), the per-item
// formulas, T1-b2 / T2-b2 apart (F5), b2 outside by Player.log cut into connections (F7), lookup_error rows in the
// denominators (F8), recall joined by t_end (F6), c1-same as a mismatch warning (R9), D4 marks.
// Run: node test/nsobs-agg.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { aggregate, binOf, readPlayerLog, markdown } from '../nsobs-agg.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

const line = (o) => ({ v: 2, t: '2026-11-15T03:00:00.000Z', t_end: '2026-11-15T03:00:30.000Z', world: 'w', member: 'gemini', report_id: 1, trigger: 'action_replan', sent: true, play_s: 100, sess: 'S', conn: { n: 0, by: 'session_end' }, a_report_rule: 'post_fix', scenes: [], outcome: { decision: 'set', goal: null, plan: null }, ...o });
const a3 = (status, extra = {}) => ({ scene: 'a', cue: { held: true, spare_ok: false, slots: [{ item: 'CopperMiningPick' }] }, items: [{ id: 'a1', status: 'first_input' }, { id: 'a3', status, keys: [{ tile: [-1, -4] }], where: [], orig_report: 'absent', orig_absent_others_placed: true, ...extra }] });
const b = (items) => ({ scene: 'b', cue: { t1: 1 }, items });
const b2 = (src, tile, status = 'unsupported') => ({ id: 'b2', src, key: { tile, item: 'CookedSoup' }, status });

ok(binOf(0) === '0-1' && binOf(3600 * 1.5) === '1-2' && binOf(3600 * 120) === '100+' && binOf(null) === '?', 'bins by play hours');

const lines = [
  // a3 post_fix: two memory_only 5 play minutes apart (one bundle), one first_input much later (another bundle)
  line({ report_id: 1, play_s: 100, scenes: [a3('memory_only')], outcome: { decision: 'set', goal: { do: 'maintain', mode: 'repair' } } }),
  line({ report_id: 2, play_s: 400, scenes: [a3('memory_only')] }),
  line({ report_id: 3, play_s: 2000, scenes: [a3('first_input', { where: [{ key: [-1, -4], line: 'goal_now.where' }] })] }),
  // a3 left as an error by the budget (F8): in the a3 denominator and error rate
  line({ report_id: 6, play_s: 2100, scenes: [{ scene: 'a', cue: { held: true }, items: [{ id: 'a3', status: 'lookup_error', why: 'budget' }] }] }),
  // pre_fix: apart
  line({ report_id: 4, play_s: 150, a_report_rule: 'pre_fix', scenes: [a3('report_defect')] }),
  // not sent: out
  line({ report_id: 5, play_s: 160, sent: false, scenes: [a3('memory_only')] }),
  // connection 0: report #24 T1 chest (4,1) (no route before it), #25 T2 chest (9,9) (no route only after)
  line({ report_id: 24, play_s: 300, scenes: [b([{ id: 'b1', src: 'T1', key: { tile: [4, 1], item: 'CookedSoup' }, status: 'first_input' }, b2('T1', [4, 1])])] }),
  line({ report_id: 25, play_s: 310, scenes: [b([b2('T2', [9, 9])])] }),
  // connection 1 of the same sess (a rejoin): report #24 again, chest (4,1) — the no route of connection 0 must not count
  line({ report_id: 24, play_s: 5000, conn: { n: 1, by: 'session_end' }, scenes: [b([b2('T1', [4, 1])])] }),
  // T3: memory_only and nowhere
  line({ report_id: 26, play_s: 320, scenes: [b([{ id: 'b1', src: 'T3', key: { item: 'Fiber' }, status: 'memory_only' }, { id: 'b1', src: 'T3', key: { item: 'Tin' }, status: 'nowhere' }])] }),
  // c1 prev, one closed later (left out); c1 same memory_only (a mismatch)
  line({ report_id: 27, play_s: 330, trigger: 'periodic', scenes: [{ scene: 'c', cue: { periodic: true }, items: [{ id: 'c1', session: 'prev', end: 'session_end', key: 'x', status: 'memory_only' }, { id: 'c1', session: 'prev', end: 'unclosed', key: 'y', status: 'memory_only', closed_later: true }, { id: 'c1', session: 'same', key: 'z', status: 'memory_only' }] }] }),
  line({ skip: 'no memory context', sent: true }),
];
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'nsobs-agg-'));
const PL = path.join(T, 'Player.log');
fs.writeFileSync(PL, [
  '[AIPlayerSpike] t=10.0 @Gemini PLANNER: report #1 sent (x)',
  ...[2, 3, 6].map((n) => `[AIPlayerSpike] t=${10 + n}.0 @Gemini PLANNER: report #${n} sent (x)`),
  '[AIPlayerSpike] t=50.5 @Gemini BASE: remembered chest (4,1) with CookedSoup: no route (no path)',
  '[AIPlayerSpike] t=51.5 @Gemini BASE: remembered chest (4,1) with CookedSoup: no route (no path)',
  '[AIPlayerSpike] t=60.0 @Gemini PLANNER: report #24 sent (x)',
  '[AIPlayerSpike] t=61.0 @Gemini PLANNER: report #25 sent (x)',
  '[AIPlayerSpike] t=62.0 @Gemini PLANNER: report #26 sent (x)',
  '[AIPlayerSpike] t=63.0 @Gemini PLANNER: report #27 sent (x)',
  '[AIPlayerSpike] t=70.0 @Gemini BASE: remembered chest (9,9): no route (later than the report)',
  // the rejoin in the same process: report numbers restart
  '[AIPlayerSpike] t=900.0 @Gemini PLANNER: report #1 sent (x)',
  '[AIPlayerSpike] t=950.0 @Gemini PLANNER: report #24 sent (x)',
].join('\n') + '\n');
const pieces = await readPlayerLog(PL);
ok(pieces.length === 2 && pieces[0].reports.get('gemini#24') === 60 && pieces[1].reports.get('gemini#24') === 950 && pieces[0].noRoute.get('gemini|4,1')?.n === 2 && !pieces[1].noRoute.size, `Player.log cut where the report numbers restart: two connections (${pieces.length}) (F7)`);
// recall.jsonl: written ~30 s after the observe line's t, near its t_end (F6)
const recall = [{ t: '2026-11-15T03:00:30.500Z', world: 'w', member: 'gemini', report_id: 1, rounds: [{ result: '분해 및 수리 작업대 타일 -1,-4' }] }];
const A = aggregate({ lines, recall, logs: pieces.map((p) => ({ ...p, sess: null, conn: null })), minBundles: 2 });
const row = (item, bin = '0-1') => A.table.find((r) => r.item === item && r.bin === bin);
ok(A.skipped.unsent === 1 && A.skipped.skip === 1, `unsent and skip lines left out (${JSON.stringify(A.skipped)})`);
ok(A.logs.length === 2 && A.logs.some((x) => x.key === 'S|0' && x.piece === 0) && A.logs.some((x) => x.key === 'S|1' && x.piece === 1), `each Player.log piece matched to its (sess, connection) (${JSON.stringify(A.logs.map((x) => [x.key, x.piece]))})`);
const ra = row('a3');
ok(ra?.calls === 4 && Math.abs(ra.metric_calls.value - 2 / 3) < 1e-9 && ra.lookup_error === 0.25 && ra.d4.lookup_ok === false, `a3: the budget row is in the calls and the error rate 25% (F8) (${ra?.lookup_error})`);
ok(ra?.bundles === 3 && ra.metric_bundles.value === 0.5, `a3 bundles: (100, 400) one, 2000 one, the error row (no key) its own — first-call status → 1/2 (${JSON.stringify(ra?.metric_bundles)})`);
ok(ra?.outcome.memory_only.repair === 1, `outcome proxy: a maintain repair answer is "repair" (${JSON.stringify(ra?.outcome)})`);
ok(ra?.recall_reached === 1, 'recall joined by t_end (30 s after t): the recall result named the tile (F6)');
ok(A.pre_fix.length === 1 && A.pre_fix[0].report_defect === 1, 'pre_fix report_defect in its own table');
const t1 = row('T1-b2'), t2 = row('T2-b2'), t1late = row('T1-b2', '1-2');
ok(t1?.metric_calls.value === 1 && t2?.metric_calls.value === 0, `T1-b2 and T2-b2 apart: (4,1) no route before #24 → 1/1; (9,9) only after #25 → 0/1 (F5) (${t1?.metric_calls.value} / ${t2?.metric_calls.value})`);
ok(t1late?.metric_calls.value === 0, `connection 1's #24 at (4,1): connection 0's no route does not count (F7) (${JSON.stringify(t1late?.metric_calls)})`);
ok(row('T3-b1')?.metric_calls.value === 0.5, 'T3-b1: memory_only/(memory_only+nowhere) = 1/2');
const rp = row('c1-prev'), rs = row('c1-same');
ok(rp?.calls === 1 && rp.prev?.session_end === 1, 'c1-prev: counts only, closed_later left out, split by end');
ok(rs?.warning === '기록 불일치 1건' && rs.d4.metric === null, `c1-same: a mismatch warning, no threshold (R9) (${rs?.warning})`);

// F9: one 2-minute periodic cue for an hour: 30 calls, the station in the first input every time but one
{
  const L = [];
  for (let i = 0; i < 30; i++) L.push(line({ report_id: 100 + i, play_s: 100 + i * 120, scenes: [a3(i === 7 ? 'memory_only' : 'first_input', i === 7 ? {} : { where: [{ key: [-1, -4], line: 'places#3' }] })] }));
  const A9 = aggregate({ lines: L, minBundles: 1 });
  const r9 = A9.table.find((r) => r.item === 'a3');
  ok(r9.bundles === 5 && r9.metric_bundles.value === 0 && r9.any_memory_only_bundles === 1, `F9: bundles of 10 minutes from their first call (5, not one long chain), first-call status → 0%, one bundle with a memory_only counted apart (${r9.bundles}, ${r9.metric_bundles.value}, ${r9.any_memory_only_bundles})`);
  ok(r9.d4.metric === false, 'F9: ③ not passed by one miss among thirty');
}

// 반영 확인 N2: one long situation (a 2-minute cue for 5 hours, one key) fills ① with bundles but is one situation:
// the row says so ('한 상황 쏠림'); ① itself stays the bundle count. Six keys apart in time: six situations, no mark
{
  const L = [];
  for (let i = 0; i < 150; i++) L.push(line({ report_id: 200 + i, play_s: 18000 + i * 120, scenes: [a3('memory_only')] }));
  const r = aggregate({ lines: L, minBundles: 20 }).table.find((x) => x.item === 'a3' && x.bin === '5-10');
  ok(r && r.bundles >= 20 && r.situations === 1 && r.few_situations === true && r.d4.n_bundles === true, `N2: ${r?.bundles} bundles of one situation — situations 1, marked, ① still by bundles (${r?.situations})`);
  ok(/\| a3 \| 5-10 \| \d+ \| \d+\(\d+\) \| 1 \(한 상황 쏠림\) \|/.test(markdown(aggregate({ lines: L, minBundles: 20 }))), 'N2: the table has the situation count and the mark beside the bundles');
  // six short situations, each 3 calls 2 minutes apart, an hour between them; each its own key (tile)
  const L6 = [];
  for (let s = 0; s < 6; s++) for (let j = 0; j < 3; j++) L6.push(line({ report_id: 400 + s * 3 + j, play_s: 4000 + s * 3600 * 0.15 + j * 120, scenes: [a3('memory_only', { keys: [{ tile: [s, 0] }] })] }));
  const r6 = aggregate({ lines: L6, minBundles: 1 }).table.find((x) => x.item === 'a3');
  ok(r6 && r6.situations === 6 && r6.few_situations === false, `N2: six keys → six situations, no mark (${r6?.bundles} bundles, ${r6?.situations} situations)`);
  // the same key coming back after a gap longer than a bundle window is another situation
  const Lg = [line({ report_id: 500, play_s: 4000, scenes: [a3('memory_only')] }), line({ report_id: 501, play_s: 4000 + 1800, scenes: [a3('memory_only')] })];
  const rg = aggregate({ lines: Lg, minBundles: 1 }).table.find((x) => x.item === 'a3');
  ok(rg && rg.bundles === 2 && rg.situations === 2, `N2: the same key back after 30 play minutes: a new situation (${rg?.situations})`);
}
const md = markdown(A);
ok(/# 비발화 근거 관측 집계/.test(md) && /\| a3 \| 0-1 \|/.test(md) && /기록 불일치 1건/.test(md), 'markdown has the item table and the c1-same warning');
fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
