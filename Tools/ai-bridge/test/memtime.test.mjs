// 기억 SQLite B12 memTime (design-v3 3.5; v2 4.4 C6~C8; v1 11) — E6: off is the bytes of before (the same query with and
// without t, no real time anywhere), the U1 time forms and midnight, the t reading table (absolute only, relative words
// refused), FAC_SHOW, the attempt's end place, the heard line's clock (D8), lines (N2), plan.mjs (ctx.memTime, plan.jsonl mem_time only when on).
// Run: KG_DATA=<Tools/knowledge/data> node test/memtime.test.mjs. Writes only under the OS temp folder. Local time: the
// world's times are made from local dates, so the checks hold in any time zone.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import * as M from '../memgraph.mjs';
import * as R from '../memrender.mjs';
import * as Q from '../memquery.mjs';
import { createPlan } from '../plan.mjs';
import * as kg from '../../knowledge/kg.mjs';

M.linksFollow(true);
const HERE = path.dirname(fileURLToPath(import.meta.url));
const game = M.loadGame(process.env.KG_DATA || M.DEFAULT_KG);
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${String(extra).slice(0, 1500)}` : ''}`); } else console.log(`  [OK] ${what}`); };
const safe = (f) => { try { return f(); } catch (e) { return `THROW ${e.message}`; } };
if (!game) { console.log('needs the game graph (KG_DATA)'); process.exit(1); }

// ---------------------------------------------------------------- the made-up world (local dates)
const T = (mo, d, h, mi, s = 0) => new Date(2026, mo - 1, d, h, mi, s).getTime() / 1000;
const NOW = new Date(2026, 10, 24, 14, 2, 0).getTime();   // 11/24 (화) 14:02 local
const ROOT = fs.mkdtempSync(path.join(os.tmpdir(), 'memtime-test-'));
const W = 'b'.repeat(32), dir = path.join(ROOT, W, 'claude');
fs.mkdirSync(dir, { recursive: true });
const C = (o = {}) => ({ hp: 100, tool: 'WoodMiningPick', tlv: 1, wpn: 'WoodSword', wlv: 1, alv: 0, area: 'Slime', ...o });
let nid = 0;
const E = (kind, play, t, o = {}) => ({ id: ++nid, sess: 's1', t, play, world: W, char: 'claude', kind, run: o.run ?? null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} });
const ev = [
  E('session_start', 0, T(11, 20, 10, 0)),
  E('fight', 300, T(11, 20, 10, 5), { ents: ['enemy:Caveling', 'cell:-5,7', 'area:Slime'], d: { secs: 9, enemies: { Caveling: 1 }, with: [], downs: 0, boss: '', c: C({ cell: '-5,7' }) } }),
  E('goal_start', 1000, T(11, 23, 23, 50), { run: 's1.1', ents: ['item:CopperOre'], src: 'llm', d: { key: 'gather:CopperOre', count: 5, source: 'llm' } }),
  E('down', 1900, T(11, 24, 0, 5), { run: 's1.1', ents: ['enemy:Caveling', 'area:Slime'], d: { cause: '2026-11-24 00:05:00 (-70.0,120.0) 적 근처(Caveling 1.4)', enemies: ['Caveling'], c: C() } }),
  E('goal_end', 2200, T(11, 24, 0, 10), { run: 's1.1', ents: ['item:CopperOre', 'area:Slime'], d: { run: 's1.1', key: 'gather:CopperOre', item: 'CopperOre', count: 5, start: 0, outcome: 'blocked', got: 1, secs: 1200, downs: 1, down_by: ['Caveling'], tile: [-71, 121], play0: 1000, play1: 2200, t0: T(11, 23, 23, 50), t1: T(11, 24, 0, 10) } }),
  E('goal_start', 3000, T(11, 24, 10, 0), { run: 's1.2', ents: ['item:TinOre', 'cell:-2,3'], src: 'llm', d: { key: 'gather:TinOre', count: 3, source: 'llm' } }),
  E('goal_end', 4800, T(11, 24, 10, 30), { run: 's1.2', ents: ['item:TinOre'], d: { run: 's1.2', key: 'gather:TinOre', item: 'TinOre', count: 3, outcome: 'completed', got: 3, secs: 1800, play0: 3000, play1: 4800 } }),
  E('goal_start', 5000, T(11, 24, 11, 0), { run: 's1.3', ents: ['item:IronOre'], src: 'llm', d: { key: 'gather:IronOre', count: 2, source: 'llm' } }),
  E('goal_end', 6200, T(11, 24, 11, 20), { run: 's1.3', ents: ['item:IronOre', 'cell:1,1'], d: { run: 's1.3', key: 'gather:IronOre', item: 'IronOre', count: 2, outcome: 'completed', got: 2, secs: 1200, play0: 5000, play1: 6200 } }),
  E('chat', 7000, T(11, 24, 13, 50), { src: 'host', ents: ['player:Luminous'], d: { from: 'Luminous', role: 'host', text: '구리 좀 캐 와', to: ['Claude'] } }),
  E('plan_result', 7100, 0, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'gather CopperOre 5', why: '구리가 필요' } }),   // no time
];
fs.writeFileSync(path.join(dir, 'events.jsonl'), ev.map((e) => JSON.stringify(e)).join('\n') + '\n');
fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 7200 }));
// facilities without a recipe list it has seen: more than FAC_SHOW (4), so the index line counts the rest while off
const facs = Object.keys(game.nodes).filter((k) => /^o:\d+$/.test(k) && kg.isFacility(game, k) && !(game.in[k]?.crafted_at || []).length).slice(0, 6);
fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ version: 1, seenId: [3050, ...facs.map((k) => +k.slice(2))], seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
const open = (time) => { const c = M.context({ root: ROOT, world: W, member: 'claude', game, tile: [0, 0] }); c.recvAt = NOW; if (time) c.memTime = true; return c; };
const off = open(false), on = open(true);
const q = (c, x) => M.runQuery(c, x);

// ---------------------------------------------------------------- 1. off: the bytes of before
console.log('1. memTime off');
const QS = [{ q: 'when', ago_min: [100000, 0] }, { q: 'when', ago_min: [100000, 0], kind: 'down' }, { q: 'about', target: 'o:3050' }, { q: 'find', text: '구리' }, { q: 'goal', key: 'g:gather:CopperOre' }, { q: 'goal', key: 'g:gather:TinOre' }, { q: 'follow', id: 'r:s1.1' }, { q: 'follow', id: 'e:5' }, { q: 'about', target: 'p:Luminous' }];
const TS = [['11/24', '11/24'], ['오늘', '지금'], 'x'];
const sameOff = QS.every((x) => TS.every((t) => { const a = q(off, x), b = q(off, { ...x, t }); return a.text === b.text && a.hits === b.hits && a.err === b.err && !('lines' in b); }));
ok(sameOff, `off: every query (${QS.length}) with t (an absolute one, relative words, garbage) = without it, no lines field (t is not read)`);
const offAll = [M.memoryIndex(off), ...QS.map((x) => q(off, x).text), M.runQueries(off, QS.slice(0, 3)).text].join('\n');
ok(!/\((오늘|어제|\d{1,2}\/\d{1,2}) \d\d:\d\d\)|\] (어제|\d{1,2}\/\d{1,2}) \d\d:\d\d|끝날 때 서 있던 자리|, 끝 |지금 시각|^지금 \d/m.test(offAll), 'off: no real time, no end place, no now line anywhere (index, queries, batch head)');
const facLine = M.memoryIndex(off).split('\n').find((l) => l.includes('레시피 목록이 없는 시설')) || '';
ok(/레시피 목록이 없는 시설 6종\(.* 외 2\)/.test(facLine) && facs.filter((k) => facLine.includes(`${k} `)).length === 4 && facs.slice(4).every((k) => !M.memoryIndex(off).includes(`${k} `)), `off: the index names FAC_SHOW (4) facilities and counts the rest (${facs.length} seen: "외 2")`);
// a query with ago_min only (the old reading) — the frozen prefetch keeps t as written (absolute: the same range later)
ok(JSON.stringify(Q.freezeQueries([{ q: 'when', ago_min: [60, 0], t: ['11/24 09:00', '11/24 10:00'] }], { tile: [0, 0], play: 7200 })[0]) === JSON.stringify({ q: 'when', t: ['11/24 09:00', '11/24 10:00'], play: [3600, 7200] }), 'freezeQueries: t kept as written (ago_min frozen to play as before)');

// ---------------------------------------------------------------- 2. the U1 forms, midnight
console.log('2. time forms');
const u1 = (h) => (typeof R.clockU1 === 'function' ? R.clockU1(h, NOW) : 'MISSING');
const forms = [[T(11, 24, 14, 1), '오늘 14:01'], [T(11, 24, 0, 0), '오늘 00:00'], [T(11, 23, 23, 59, 59), '어제 23:59'], [T(11, 23, 0, 0), '어제 00:00'], [T(11, 22, 23, 59), '11/22 23:59'], [T(1, 5, 9, 7), '1/5 09:07'], [0, ''], [-5, '']];
ok(forms.every(([t, w]) => u1(t) === w), `U1 forms by local midnight: ${forms.map(([t]) => JSON.stringify(u1(t))).join(' ')}`);
const nyNow = new Date(2027, 0, 1, 0, 30).getTime(), monNow = new Date(2026, 11, 1, 8, 0).getTime();
ok(safe(() => R.clockU1(new Date(2026, 11, 31, 23, 0).getTime() / 1000, nyNow)) === '어제 23:00' && safe(() => R.clockU1(new Date(2026, 10, 30, 22, 15).getTime() / 1000, monNow)) === '어제 22:15' && safe(() => R.clockU1(new Date(2026, 10, 29, 22, 15).getTime() / 1000, monNow)) === '11/29 22:15',
  'midnight across a year and a month: 12/31 23:00 at 1/1 00:30 is 어제; 11/30 at 12/1 is 어제, 11/29 is 11/29');
// 기억고침묶음 1: one time per line, by the real clock (clockRel) — today relative from the real now, yesterday / before as U1
const rl = (u) => (typeof R.clockRel === 'function' ? R.clockRel(u, NOW) : 'MISSING'), NS = NOW / 1000;
const rforms = [[NS - 30, '방금'], [NS + 60, '방금'], [NS - 83 * 60, '83분 전'], [NS - 89 * 60, '89분 전'], [NS - 90 * 60, '2시간 전'], [NS - 190 * 60, '3시간 전'], [T(11, 24, 0, 0), '14시간 전'], [T(11, 23, 23, 59, 59), '어제 23:59'], [T(11, 22, 23, 59), '11/22 23:59'], [0, ''], [-5, '']];
ok(rforms.every(([t, w]) => rl(t) === w), `clockRel: today by the minute / hour from the real now, yesterday "어제 HH:MM", before "M/D HH:MM": ${rforms.map(([t]) => JSON.stringify(rl(t))).join(' ')}`);
const wl = q(on, { q: 'when', ago_min: [100000, 0] }).text;
ok(wl.includes('[e:2] 11/20 10:05 싸움') && wl.includes('[e:3] 어제 23:50 목표 시작') && wl.includes('[e:4] 14시간 전 쓰러짐') && /\[e:11\] 2분 전 판단/.test(wl) && !/ \((오늘|어제|\d+\/\d+) \d\d:\d\d\)/.test(wl),
  'evLine head: ONE time by the real clock — the older day, yesterday before midnight, today "14시간 전" (00:05 at 14:02); no real time (t 0): its play time as before ("2분 전"); no "(오늘 …)" tag', wl);
const idx = M.memoryIndex(on), idxLines = idx.split('\n');
ok(idxLines[0] === '지금 11/24(화) 14:02' && idxLines[1].startsWith('memory_index ('), 'index: the first line is the real time now (C8), then the head as before', idxLines.slice(0, 2).join('\n'));
ok(/o:3050 .*마지막 14시간 전 ·/.test(idx) && /p:Luminous .*마지막 12분 전 ·/.test(idx) && !/\((오늘|어제) /.test(idx), 'index "마지막": the enemy row (its last event, 00:05) and the mate row (the host\'s words, 13:50) by the real clock, one time each', idx);
ok(facs.length === 6 && facs.every((k) => idx.includes(`${k} `)) && !/레시피 목록이 없는 시설 6종\([^)]*외 /.test(idx), 'index with memTime: FAC_SHOW gone — every facility named');
ok(M.runQueries(on, [{ q: 'goal', key: 'g:gather:TinOre' }]).text.split('\n')[0].endsWith(' / 지금 시각 11/24(화) 14:02'), 'runQueries head: " / 지금 시각 11/24(화) 14:02" at its end');

// ---------------------------------------------------------------- 3. runLine: end place and end time
console.log('3. attempt line end');
const g1 = q(on, { q: 'goal', key: 'g:gather:CopperOre' }).text, g2 = q(on, { q: 'goal', key: 'g:gather:TinOre' }).text, g3 = q(on, { q: 'goal', key: 'g:gather:IronOre' }).text;
// (goal rows: the head is the attempt's end by the real clock, so the end time is not written again — 기억고침묶음 1)
ok(g1.includes('\n- 14시간 전 [r:s1.1] gather:CopperOre×5 → 막힘 1/5, 20분, 쓰러짐 1(동굴인(Caveling)) · 끝날 때 서 있던 자리 tile:-71,121\n'), 'goal row: "- 14시간 전" (the end, 00:10, by the real clock), the exact end tile, no ", 끝 …" again', g1);
ok(/\n- 4시간 전 \[r:s1\.2\][^\n]* · 끝날 때 서 있던 자리 tile:-?\d+,-?\d+\(16칸 묶음 가운데\)\(장소 추정\)\n/.test(g2), 'no place on the end: the run\'s own cell, "(16칸 묶음 가운데)(장소 추정)"', g2);
ok(/\n- 3시간 전 \[r:s1\.3\][^\n]* · 끝날 때 서 있던 자리 tile:-?\d+,-?\d+\(16칸 묶음 가운데\)\n/.test(g3) && !/s1\.3[^\n]*장소 추정/.test(g3), 'a cell on the end itself: "(16칸 묶음 가운데)", not estimated', g3);
// 기억고침묶음 1: with memTime only the times change (and the end places): the other queries' text with every time token
// normalised and the end places taken out = the off text (when's head adds "(실제 시각)", left out here)
const TT = (x) => x.replace(/(방금|\d+분 전|\d+(?:\.\d)?시간 전|어제 \d\d:\d\d|\d{1,2}\/\d{1,2} \d\d:\d\d)/g, 'T');
const strip1 = (x) => TT(x.replace(/ · 끝날 때 서 있던 자리 tile:-?\d+,-?\d+(?:\(16칸 묶음 가운데\))?(?:\(장소 추정\))?/g, '')).replace(/, 끝 T/g, '');
const sameShape = QS.filter((x) => x.q !== 'when').filter((x) => strip1(q(on, x).text) !== strip1(q(off, x).text));
ok(!sameShape.length, `memTime on: every other query (${QS.filter((x) => x.q !== 'when').length}) = off but for its time tokens and end places`, sameShape.map((x) => `${JSON.stringify(x)}\n${strip1(q(on, x).text)}\n---\n${strip1(q(off, x).text)}`).join('\n'));
const rl1 = R.runLine(on, on.store.run('s1.1')), rl0 = R.runLine(on, on.store.run('s1.1'), true), rlOff = R.runLine(off, off.store.run('s1.1'), true);
ok(rl1.endsWith(' · 끝날 때 서 있던 자리 tile:-71,121, 끝 14시간 전') && rl0.endsWith(' · 끝날 때 서 있던 자리 tile:-71,121') && rlOff === R.runLine(off, off.store.run('s1.1')) && !rlOff.includes('끝날 때 서 있던 자리'), 'an attempt line with no time at its head (p: about "결과", chain "마지막"): ", 끝 14시간 전" by the real clock; runLine(…, true): the end place only; off: the flag changes nothing', rl1);
const offG1 = q(off, { q: 'goal', key: 'g:gather:CopperOre' }).text;
ok(!offG1.includes('끝날 때 서 있던 자리') && TT(g1.replace(' · 끝날 때 서 있던 자리 tile:-71,121', '')) === TT(offG1), 'the on text = the off text with its times on the real clock and the end place only', `${TT(g1)}\n---\n${TT(offG1)}`);

// ---------------------------------------------------------------- 4. t
console.log('4. t');
const tr = (t) => (typeof Q.tRange === 'function' ? Q.tRange(on, { t }) : { err: 'MISSING' });
const D = (mo, d, h = 0, mi = 0) => new Date(2026, mo - 1, d, h, mi).getTime() / 1000;
const table = [
  [['11/16 13:45', '11/16 15:00'], D(11, 16, 13, 45), D(11, 16, 15, 0) + 59.999, '11/16 13:45~11/16 15:00', []],
  [['11/16', '11/16'], D(11, 16), D(11, 17) - 0.001, '11/16 00:00~11/16 24:00', []],
  [[D(11, 16, 9), D(11, 16, 10)], D(11, 16, 9), D(11, 16, 10), '11/16 09:00~11/16 10:00', []],
  [[`${D(11, 16, 9)}`, `${D(11, 16, 10)}`], D(11, 16, 9), D(11, 16, 10), '11/16 09:00~11/16 10:00', []],
  [['11/16 15:00', '11/16 13:45'], D(11, 16, 13, 45), D(11, 16, 15, 0) + 59.999, '11/16 13:45~11/16 15:00', ['앞뒤를 바로잡음']],
  ['11/16', D(11, 16), D(11, 17) - 0.001, '11/16 00:00~11/16 24:00', ['t 하나를 [그것, 그것]으로 읽음']],
  [['11/16'], D(11, 16), D(11, 17) - 0.001, '11/16 00:00~11/16 24:00', ['t 하나를 [그것, 그것]으로 읽음']],   // B13 다섯 번째 실기: a list of one = one value
  [['11/16 13:45'], D(11, 16, 13, 45), D(11, 16, 13, 45) + 59.999, '11/16 13:45~11/16 13:45', ['t 하나를 [그것, 그것]으로 읽음']],
  [['11/16 00:00', '11/16 24:00'], D(11, 16), D(11, 17) - 0.001, '11/16 00:00~11/16 24:00', []],   // the head's own form read back (review-7 사1)
  [['11/16 24:00', '11/17'], D(11, 17), D(11, 18) - 0.001, '11/16 24:00~11/17 24:00', []],
  [[1e8, 99999999999], 1e8, 99999999999, `${R.clockAbs ? R.clockAbs(1e8) : ''}~${R.clockAbs ? R.clockAbs(99999999999) : ''}`, []],
  [['11/30', '11/30'], new Date(2025, 10, 30).getTime() / 1000, new Date(2025, 11, 1).getTime() / 1000 - 0.001, '11/30 00:00~11/30 24:00', []],   // after now: the year before
  [[' 1/5 ', '1/5 9:07'], new Date(2026, 0, 5).getTime() / 1000, new Date(2026, 0, 5, 9, 7).getTime() / 1000 + 59.999, '1/5 00:00~1/5 09:07', []],
];
const near = (a, b) => Math.abs(a - b) < 1e-6;
const tBad = table.filter(([t, f, e, txt, notes]) => { const r = tr(t); return !r || r.err || !near(r.from, f) || !near(r.to, e) || r.text !== txt || JSON.stringify(r.notes) !== JSON.stringify(notes); });
ok(!tBad.length, `t reading table (${table.length}): minute / day / unix / unix string / ends put right / one value / a later date = the year before / spaces and a one-digit hour`, tBad.map(([t]) => JSON.stringify({ t, got: tr(t) })).join('\n'));
const refused = [[90, 30], [5, 10], [1.7e12, 1.8e12], [99999999, 1e8], [1e11, 1e11], ['1700000000000', '1800000000000'], ['오늘', '지금'], ['어제 13:00', '11/24'], ['11/24', 'now'], ['today', '11/24'], ['3시간 전', '11/24'], ['2/30', '2/30'], ['11/24 25:00', '11/24'], ['11/24 9:5', '11/24'], ['오늘'], ['11/1', '11/2', '11/3'], [null, '11/24'], ['2026-11-24', '11/24']];
const rBad = refused.filter((t) => { const r = tr(t); return !r?.err || !r.err.includes('결과 머리의 지금 시각 참고'); });
ok(!rBad.length, `t refused (${refused.length}): relative words, impossible dates and times, wrong counts, other forms — each with how to write it`, rBad.map((t) => JSON.stringify({ t, got: tr(t) })).join('\n'));
const num = q(on, { q: 'when', t: [90, 30] });
ok(num.err === 'arg' && num.hits === 0 && num.text.includes("t의 '90'를 읽지 못함") && num.text.includes('유닉스 초'), 'when t: [90, 30] (ago_min\'s numbers in t): err arg with how to write it — not a 1970 range (review-7 중1)', num.text);
const ge = wl.split('\n').find((l) => l.startsWith('[e:5] ')) || '';
ok(ge.startsWith('[e:5] 14시간 전 [r:s1.1]') && ge.endsWith(' · 끝날 때 서 있던 자리 tile:-71,121') && !ge.includes(', 끝 '), 'goal_end event line: the end place only — its time is the head\'s, not written twice (review-7 중2)', ge);
const rel = q(on, { q: 'when', t: ['오늘', '지금'] });
ok(rel.err === 'arg' && rel.hits === 0 && rel.text.includes("t의 '오늘'를 읽지 못함(상대 낱말은 받지 않음)") && rel.text.includes('절대 시각으로(결과 머리의 지금 시각 참고)'), 'when with a relative word: err arg, "상대 낱말은 받지 않음", the absolute forms', rel.text);
ok(['about', 'find'].every((k) => { const r = q(on, { q: k, target: 'o:3050', text: '구리', t: ['어제', '오늘'] }); return r.err === 'arg' && r.text.includes('상대 낱말'); }), 'about / find with a relative word: err arg too');
const w1 = q(on, { q: 'when', t: ['11/24', '11/24'] });
ok(w1.text.startsWith('구간 11/24 00:00~11/24 24:00(실제 시각, 시각 모름 1개 뺌): 사건 7개(쓰러짐 1 · 목표 끝 3 · 목표 시작 2 · 말 1), 시간순\n(이 구간 앞에 시작해 이어지던 목표) [e:3] ') && w1.hits === 7 && w1.text.includes('[e:4]') && w1.text.includes('[e:10]') && !w1.text.includes('[e:11]') && !w1.err,
  'when t only (no ago_min): that day\'s events, the one without a time left out and counted, the range in the head', w1.text);
const w2 = q(on, { q: 'when', t: ['11/23 23:00', '11/24 00:07'] });
ok(w2.text.includes('[e:3]') && w2.text.includes('[e:4]') && !w2.text.includes('[e:5]') && w2.hits === 2, 'when t across midnight: 23:50 and 00:05, not 00:10', w2.text);
const w3 = q(on, { q: 'when', t: ['11/24', '11/24'], ago_min: [1000, 80] });
ok(w3.text.startsWith('구간 11/24 00:00~11/24 24:00(실제 시각) · 어제 21:22~80분 전(실제 시각)과 겹치는 것: 사건 6개(') && w3.text.includes('[e:4]') && w3.text.includes('[e:9]') && !w3.text.includes('[e:10]') && w3.hits === 6, 'when t and ago_min: both, ago_min by the real clock too (of that day, 00:05 … 11:20 are 80 real minutes ago or more; 13:50 is not)', w3.text);
// 기억고침묶음 1: ago_min alone by the real clock (memTime on) — 300 minutes = since 09:02 real: e:6 … e:10, and e:11 (no real
// time: by its play, 2 minutes ago); off: by the play clock (every event: play 0 … 7100 is within 300 play minutes)
const wa = q(on, { q: 'when', ago_min: [300, 0] }), wo = q(off, { q: 'when', ago_min: [300, 0] });
ok(wa.text.startsWith('5시간 전~방금(실제 시각): 사건 6개(') && ['[e:6]', '[e:9]', '[e:10]', '[e:11]'].every((x) => wa.text.includes(x)) && !wa.text.includes('[e:5]') && wa.hits === 6 && wo.text.startsWith('5.0시간 전~방금: 사건 10개') && wo.hits === 10,
  'when ago_min with memTime: the real window (5시간 전~방금(실제 시각)), a record without a real time by its play; off: the play window as before', `${wa.text.split('\n')[0]} | ${wo.text.split('\n')[0]}`);
const fz = Q.freezeQueries([{ q: 'when', ago_min: [300, 0] }], { tile: [0, 0], play: 7200, realNow: NS })[0];
ok(JSON.stringify(fz) === JSON.stringify({ q: 'when', play: [-10800, 7200], real: [NS - 18000, NS] }) && q(on, fz).hits === wa.hits && q(on, fz).text === wa.text && q(off, fz).text === q(off, { q: 'when', play: [-10800, 7200] }).text,
  'freezeQueries with realNow (plan.mjs, memTime on only): + real: the real window; read back with memTime it is the same window, off it is not read', JSON.stringify(fz));
const gb = q(on, { q: 'goal', key: 'g:gather:TinOre', before: 200 }), gbo = q(off, { q: 'goal', key: 'g:gather:TinOre', before: 200 });
ok(gb.text.includes('[r:s1.2]') && !gbo.text.includes('[r:s1.2]'), 'goal before (minutes) by the real clock with memTime (10:30 is 212 real minutes ago; 40 play minutes): the same clock as its rows', `${gb.text.split('\n')[0]} | ${gbo.text.split('\n')[0]}`);
const w4 = q(on, { q: 'when', t: ['11/24 10:00', '11/24 10:00'], kind: 'goal_start' });
ok(w4.hits === 1 && w4.text.includes('[e:6]'), 'when t + kind: the kind filter as before', w4.text);
const a1 = q(on, { q: 'about', target: 'o:3050', t: ['11/20', '11/20'] }), a0 = q(on, { q: 'about', target: 'o:3050' });
ok(a1.text.startsWith('(구간 11/20 00:00~11/20 24:00(실제 시각) — 사건·시도 줄만 이 구간, 끝의 [ ] 칸은 그대로)') && a1.text.includes('[e:2]') && !a1.text.includes('[e:4]') && a0.text.includes('[e:4]') && a1.hits < a0.hits,
  'about t: the thing\'s events of the range only, the range in the head', a1.text);
const a2 = q(on, { q: 'about', target: 'o:3050', t: ['11/21', '11/22'] });
ok(a2.text.includes('이 구간에 사건 기록 없음'), 'about t with nothing in the range: "이 구간에 사건 기록 없음"', a2.text);
const a3 = q(on, { q: 'about', target: 'p:Luminous', t: ['11/24', '11/24'] });
// 기억고침묶음 5 (B13 T3): a player is filtered by t — every section of the range only; none: "이 구간에 겪은 일 0개"
const a3all = q(on, { q: 'about', target: 'p:Luminous' }), a4 = q(on, { q: 'about', target: 'p:Luminous', t: ['11/21', '11/22'] });
ok(a3.text.startsWith('(구간 11/24 00:00~11/24 24:00(실제 시각) — p: 대상은 칸마다(들은 말 포함) 이 구간의 것만)\n') && a3.text.includes('[나눈 말 1]') && a3.hits === 1 && a3all.hits === 1 && !a3.err,
  'about t on a player: its sections of the range only (the host\'s words of 11/24 13:50), the head says so', a3.text);
ok(a4.text === '(구간 11/21 00:00~11/22 24:00(실제 시각) — p: 대상은 칸마다(들은 말 포함) 이 구간의 것만)\np:Luminous Luminous(호스트): 이 구간에 겪은 일 0개(부탁받은 일·주고받은 것·함께 한 일·나눈 말·함께 싸움·들은 말 모두 이 구간에 없음)' && a4.hits === 0 && !a4.err,
  'about t on a player, nothing in the range: "이 구간에 겪은 일 0개" (not the other days\' lines — B13 T3)', a4.text);
const noT = ['tile:-70,120', 'g:gather:CopperOre', 'e:5', 'r:s1.1'].map((k) => [k, q(on, { q: 'about', target: k, t: ['11/24'] }), q(on, { q: 'about', target: k }), q(off, { q: 'about', target: k, t: ['11/24'] }), q(off, { q: 'about', target: k })]);
ok(noT.every(([k, r, r0, f, f0]) => r.err === 'arg' && r.hits === 0 && r.text.startsWith(`about ${k}: 이 대상은 시각(t)으로 거를 수 없음`) && r.text.includes(k.startsWith('tile:') ? `{"q":"near","place":"${k}","t":["11/24"]}` : '{"q":"when","t":["11/24"]') && (k !== 'g:gather:CopperOre' || r.text.includes('(그 구간 모든 목표의 끝 — 이 키의 줄을 골라 봄)')) && !r0.err && f.text === f0.text),
  'about t on tile: / g: / e: / r:: err arg with the query that answers it (never t dropped silently); without t as before; off: t not read', noT.map(([, r]) => r.text).join('\n'));
const f1 = q(on, { q: 'find', text: '구리', t: ['11/24 13:00', '11/24 14:00'] }), f0 = q(on, { q: 'find', text: '구리' });
ok(f1.text.startsWith('(구간 11/24 13:00~11/24 14:00(실제 시각, 시각 모름 1개 뺌) — 사건 줄만 이 구간') && f1.text.includes('[e:10]') && !f1.text.includes('[e:5]') && f0.text.includes('[e:5]'), 'find t: the matched events of the range (the one without a time out and counted)', f1.text);
ok(q(on, { q: 'when', ago_min: [100000, 0], time: ['11/24', '11/24'] }).text === wl && q(on, { q: 'when', ago_min: [100000, 0], range: ['11/24', '11/24'] }).text === wl, 'no FIELD_ALIAS for t: "time" is not read as t ("range" stays ago_min\'s alias, unused here)');

// ---------------------------------------------------------------- 5. heard line (D8), lines (N2)
console.log('5. heard line, lines');
const hctx = (time) => ({ play: 1000, memTime: time || undefined, recvAt: NOW, store: { meta: () => ({ hostName: 'Luminous' }) } });
const hx = (t, clock) => ({ h: { id: 's9.1', t, clock, text: '안녕', from: 'Gemini', fromId: 'gemini', toNames: [], to: [], host: false, notice: false }, play: 940 });
const hl = (time, t, clock) => safe(() => R.heardLine(hctx(time), hx(t, clock)));
ok(hl(false, T(11, 24, 15, 40), '2026-11-24T15:40:12+09:00').includes('] 방금(11-24 15:40) ') && hl(true, T(11, 24, 13, 40), '2026-11-24T13:40:12+09:00').includes('] 22분 전 Gemini')
  && hl(true, T(11, 23, 23, 10), 'x').includes('] 어제 23:10 Gemini') && hl(true, 0, '2026-11-20T08:05:00').includes('] 11/20 08:05 Gemini') && hl(true, 0, '2026-11-20T08:05:00+09:00').includes(`] ${R.clockRel ? R.clockRel(Date.parse('2026-11-20T08:05:00+09:00') / 1000, NOW) : '?'} Gemini`) && hl(true, 0, '2026-11-20T08:05:00Z').includes(`] ${R.clockRel ? R.clockRel(Date.UTC(2026, 10, 20, 8, 5) / 1000, NOW) : '?'} Gemini`) && hl(true, 0, '').includes('] 방금(시각 모름) Gemini'),
  'heard line time: off "방금(11-24 15:40)" as before; on ONE time by the real clock (its t, else its local clock: "22분 전", "어제 23:10", "11/20 08:05"); not known: its play time "(시각 모름)" as before', hl(true, T(11, 24, 13, 40), ''));
const L1 = M.runQueries(on, [{ q: 'when', ago_min: [100000, 0] }]), it = L1.items[0], ev5 = it.lines.filter((l) => l.text.startsWith('[e:5] '));
ok(it.sent && it.page === 1 && it.pages === 1 && it.lines.filter((l) => l.t != null).length === 9 && ev5.length === 1 && ev5[0].t === T(11, 24, 0, 10) && it.lines.map((l) => l.text).join('\n') === L1.text.split('\n').slice(2).join('\n'),
  `items: the lines as sent, each record line with its record's real time (none for the summary and the record without one)`, JSON.stringify(it.lines));

// ---------------------------------------------------------------- 7. plan.mjs: ctx.memTime and plan.jsonl
console.log('7. plan.mjs');
const runPlan = async (memTime) => {
  const logs = [], turns = [];
  const fake = async (member, brief, turn) => { turns.push(turn); return { ok: true, text: JSON.stringify({ decision: 'hold', why: 'w', say: 's' }), ms: 5, detail: '', usage: { input: 1, output: 1 }, model: 'm', effort: 'low' }; };
  const plan = createPlan({ MEMBERS: { claude: { cli: 'claude', name: 'Claude' } }, cfg: { prefetchTtlMin: 30, aiPlayers: ROOT, recall: true }, call: fake, game,
    briefFor: () => 'BRIEF', busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) }, log: (o) => logs.push(JSON.parse(JSON.stringify(o))), recallLog: () => {},
    ...(memTime === undefined ? {} : { memTime }) });
  // plan.mjs measures the deadline with the wall clock (Date.now() - recvAt): hold the clock at NOW for this call, or the
  // fixed NOW is minutes old by the time the test runs, the deadline is hit and the model is never asked
  const realNow = Date.now; Date.now = () => NOW;
  let r; try { r = await plan({ member: 'claude', world: W, report_id: 1, goal_rev: 1, report: { wake: { trigger: 'goal_done' } } }, NOW); } finally { Date.now = realNow; }
  return { r, log: logs.at(-1), turn: turns[0] || '' };
};
const pNone = await runPlan(undefined), pOff = await runPlan(false), pOn = await runPlan(true);
const ks = (o) => Object.keys(o).filter((k) => !['ms', 'total_ms', 't'].includes(k)).join();
ok(pNone.r.status === 200 && ks(pNone.log) === ks(pOff.log) && !('mem_time' in pOff.log) && pNone.turn === pOff.turn && pOff.turn.startsWith('[보고 시각: 11/24(화) 14:02]\n') && pOn.log.mem_time === true && ks(pOn.log) === `${ks(pOff.log)},mem_time` && pOn.turn === pOff.turn,
  'plan: memTime absent = false (the same keys and turn, no mem_time); true: plan.jsonl ends with mem_time: true; the first line is the time either way', `${ks(pOn.log)}`);

// ---------------------------------------------------------------- 10. 기억고침묶음 3: when's kind = near's event section names
console.log('10. when kind');
for (const [c, nm] of [[off, 'off'], [on, 'on']]) {
  const W0 = (k) => q(c, { q: 'when', ago_min: [100000, 0], ...(k === undefined ? {} : { kind: k }) });
  const body = (r) => r.text.split('\n').slice(1).join('\n');
  const g = W0('goal'), ge2 = W0('goal_end'), ev = W0('events'), all = W0(undefined), tk = W0('talk'), tk0 = W0('chat|order');
  ok(g.text.startsWith('(값을 고쳐 읽음: kind goal→goal_end)\n') && body(g) === ge2.text && g.hits === ge2.hits && g.hits === 3 && !g.err, `${nm}: kind "goal" (near's name; 실기 T1 사건 0개) = goal_end, the reading said on its own line`, g.text.split('\n').slice(0, 2).join(' / '));
  ok(ev.text.startsWith('(값을 고쳐 읽음: kind events→거르지 않음(모든 사건))\n') && body(ev) === all.text && ev.hits === all.hits, `${nm}: kind "events" = no kind (every event, heard lines too, as without it)`);
  ok(tk.text.startsWith('(값을 고쳐 읽음: kind talk→chat|order)\n') && body(tk) === tk0.text, `${nm}: kind "talk" = chat|order (NEAR_EVENTS)`);
  ok(['down', 'goal_end', 'goal_start', 'plan_result', 'heard', 'notice', 'goal_end|down'].every((k) => !W0(k).err && !W0(k).text.startsWith('(값을')), `${nm}: the records' own kind names (down, goal_end, heard, notice …) read as before, no note`);
  const bad = W0('xyz'), bad2 = W0('goal|xyz');
  ok(bad.err === 'arg' && bad.hits === 0 && bad.text.startsWith("when의 kind 'xyz': 이런 종류는 없음. 쓸 수 있는 것: item, act, down") && bad2.err === 'arg' && bad2.text.startsWith('(값을 고쳐 읽음: kind goal→goal_end)\n') && bad2.text.includes("'xyz'"), `${nm}: an unknown kind: err arg with the names it takes (not a silent 0)`, bad.text);
  const ko = W0('목표'), pl = W0('goals');
  ok(ko.text.startsWith('(값을 고쳐 읽음: kind 목표→goal_end)\n') && pl.text.startsWith('(값을 고쳐 읽음: kind goals→goal_end)\n') && ko.hits === 3 && pl.hits === 3, `${nm}: a name with one plain meaning (Korean section name, plural) read and said`);
  // 검수 반영 사소-6: readings that would be unclear are narrowed — '말' (talk or heard?) not read, '지시' = order, 'boss' = the boss lines
  const mal = W0('말'), ji = W0('지시'), bo = W0('boss');
  ok(mal.err === 'arg' && ji.text.startsWith('(값을 고쳐 읽음: kind 지시→order)\n') && bo.text.startsWith('(값을 고쳐 읽음: kind boss→boss_seen|boss_kill|boss_left|boss_absent)\n') && !bo.err, `${nm}: '말' is err (two meanings), '지시' → order, 'boss' → the four boss kinds`, `${mal.text}\n${ji.text.split('\n')[0]}\n${bo.text.split('\n')[0]}`);
  const rq = M.runQueries(c, [{ q: 'when', ago_min: [100000, 0], kind: 'goal' }, { q: 'when', ago_min: [100000, 0], kind: 'xyz' }]);
  ok(rq.log[0].err === null && rq.log[0].hits === 3 && rq.log[1].err === 'arg', `${nm}: runQueries log: the read kind answers, the unknown one is err arg`);
}
// 기억고침묶음 3 (다): the five err arg of B13 live 5 (front.jsonl) — every one a list of one t value; read as [it, it] since b13fix, said in the head
for (const x of [{ q: 'about', target: 'p:Luminous', t: ['11/24'] }, { q: 'when', kind: 'heard', t: ['11/24'] }, { q: 'find', text: '구리', t: ['11/24'] }, { q: 'when', t: ['11/24'], kind: 'heard' }]) {
  const r = q(on, x);
  ok(!r.err && r.text.includes('t 하나를 [그것, 그것]으로 읽음'), `B13 live 5 err arg ${JSON.stringify(x)}: read now (t of one value = that day), the reading in the head`, r.text.split('\n')[0]);
}

// ---------------------------------------------------------------- 9. bridge.mjs wiring (port 0: no fixed port; review-7 사3)
console.log('9. bridge.mjs');
{
  const { spawn } = await import('node:child_process');
  const http = await import('node:http');
  fs.writeFileSync(path.join(ROOT, 'fake.mjs'), `import fs from 'node:fs'; export default async (member, brief, turn) => { fs.appendFileSync(${JSON.stringify(path.join(ROOT, 'seen.jsonl'))}, JSON.stringify({ brief, turn }) + String.fromCharCode(10)); return { ok: true, text: JSON.stringify({ decision: 'hold', why: 'w' }), ms: 5, detail: '' }; };`);
  const boot = async (name, env, cfg = {}) => {
    const BL = path.join(ROOT, `bl-${name}`); fs.mkdirSync(BL, { recursive: true }); fs.rmSync(path.join(ROOT, 'seen.jsonl'), { force: true });
    fs.writeFileSync(path.join(ROOT, `cfg-${name}.json`), JSON.stringify({ aiPlayers: ROOT, kgData: process.env.KG_DATA || null, nonSpeechObserve: { on: false }, memSqlRead: 'off', upperStrategy: false, surfaceMultiturn: false, ...cfg }));   // memsql 기본 켬: the files' path pinned (memTime's own on / off bytes)
    const base = { ...process.env }; delete base.MEM_TIME;
    const child = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], { env: { ...base, AI_BRIDGE_HOME: ROOT, AI_BRIDGE_PORT: '0', AI_BRIDGE_CONFIG: path.join(ROOT, `cfg-${name}.json`), AI_BRIDGE_FAKE_CHAT: path.join(ROOT, 'fake.mjs'), MEM_FRONT: '0', AI_BRIDGE_MEMBERS: 'claude', AI_BRIDGE_LOGS: BL, ...env }, stdio: ['ignore', 'pipe', 'pipe'] });
    let text = ''; child.stdout.on('data', (d) => (text += d)); child.stderr.on('data', (d) => (text += d));
    const port = await new Promise((r) => { const t = setInterval(() => { const m = /listening on http:\/\/127\.0\.0\.1:(\d+)/.exec(text); if (m) { clearInterval(t); r(+m[1]); } }, 50); setTimeout(() => { clearInterval(t); r(0); }, 30000); });
    const body = JSON.stringify({ member: 'claude', world: W, report_id: 3, goal_rev: 1, report: { wake: { trigger: 'goal_done' } } });
    const reply = port ? await new Promise((resolve) => { const req = http.request({ host: '127.0.0.1', port, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json' } }, (res) => { let t = ''; res.on('data', (d) => (t += d)); res.on('end', () => { try { resolve(JSON.parse(t)); } catch { resolve(null); } }); }); req.on('error', () => resolve(null)); req.end(body); }) : null;
    if (child.exitCode == null && child.signalCode == null) { const gone = new Promise((r) => child.once('exit', r)); child.kill(); await gone; }
if (process.env.MEMTIME_DBG) console.log(name, port, text.slice(0, 1500));
    const seen = fs.existsSync(path.join(ROOT, 'seen.jsonl')) ? JSON.parse(fs.readFileSync(path.join(ROOT, 'seen.jsonl'), 'utf8').trim().split('\n')[0]) : null;
    const pl = fs.existsSync(path.join(BL, 'plan.jsonl')) ? fs.readFileSync(path.join(BL, 'plan.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l)).filter((o) => o.member).at(-1) : null;
    return { port, ok: !!reply?.ok, text, seen, pl };
  };
  const b0 = await boot('none', {}), b1 = await boot('cfgoff', {}, { memTime: false }), b2 = await boot('env0', { MEM_TIME: '0' }, {});
  const isOn = (b) => b.ok && /^\[보고 시각: \d+\/\d+\([^)]\) \d\d:\d\d\]\n/.test(b.seen?.turn || '') && b.pl?.mem_time === true;
  ok(b0.port > 0 && isOn(b0) && isOn(b1) && isOn(b2) && b0.seen.brief === b1.seen.brief && b0.seen.brief === b2.seen.brief,
    'bridge.mjs (port 0): memTime always on (the time first in the turn, mem_time)', `${[b0, b1, b2].map((b) => `${b.port}/${b.ok}/${b.pl?.mem_time}`).join(' ')}
${b0.text.slice(-400)}`);
}

fs.rmSync(ROOT, { recursive: true, force: true });
console.log(fails ? `\n${fails} of ${checks} CHECKS FAILED` : `\nMEMTIME CHECKS OK (${checks})`);
process.exit(fails ? 1 : 0);
