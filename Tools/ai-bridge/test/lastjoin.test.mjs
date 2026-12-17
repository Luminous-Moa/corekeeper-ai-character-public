// lastjoin.test.mjs — 접속 끝 지시 처리 (2026-11-15; work/2026-11/2026-11-15-접속끝-지시/design.md 2판 3·4·5절): the hint rules
// of lastjoin.mjs (unit), the memory index's switch (MemIndex joinEnd: off = the join-end records are not there at all,
// K1), the memgraph fixes that show only while on (F2 the close is not a reading, the /ai goal link, the same-sess
// re-join chain), and plan.mjs: off sends the same bytes with and without the new records and the same as the plan.mjs
// and memgraph.mjs before this feature (dde56ad2); on: the block in the first calls until an accepted answer; the
// switch flipped rebuilds the index only (K2).
// Run: node test/lastjoin.test.mjs   (KG_DATA for the game graph; temp folders only)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath, pathToFileURL } from 'node:url';
import * as M from '../memgraph.mjs';
import * as F from '../front.mjs';
import { createSelector } from '../select.mjs';
import { lastJoinHint, sameWords, cutText } from '../lastjoin.mjs';
import { vitalsFrom } from './vitals-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const BR = path.resolve(HERE, '..');
const BASE = 'dde56ad2';   // base14g before this feature
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${String(extra).slice(0, 600)}` : ''}`); } else console.log(`  [OK] ${what}`); };

// ---------------------------------------------------------------- 1. lastJoinHint (unit, the index's event shape)
console.log('1. lastJoinHint');
{
  const T0 = 1_800_000_000;
  const R = (id, kind, o = {}) => ({ id, kind, t: T0 + id, sess: 's1', ...o });
  const closes = [
    R(2, 'order', { atEnd: true, text: '@Gemini 구리 광석 10개 캐 와', was: '따름', now: '접속끝', host: 'Luminous', note: '구리부터 캔다' }),
    R(3, 'order', { atEnd: true, text: '/ai goal 나무 30', was: '미룸', now: '접속끝', host: 'Luminous', note: '곡괭이가 약해 미룸' }),
    R(4, 'order', { atEnd: true, text: '@Gemini 상자 하나 만들어 줘', was: '받음', now: '접속끝', host: '', note: '' }),
  ];
  const base = [R(1, 'session_start'), ...closes, R(5, 'session_end', { closed: 3 })];
  const E5t = T0 + 5, h3 = E5t + 3 * 3600;
  const H = (ev, o = {}) => lastJoinHint({ ev, report: { wake: { trigger: 'host_said' } }, nowSec: h3, hostName: 'Luminous', ...o });

  const n = H(base);
  ok(n.log.given === true && n.log.e === 5 && n.log.items === 3 && n.log.skipped_why === undefined, 'normal: given, E = the last session_end, 3 items', JSON.stringify(n.log));
  ok(n.block.startsWith('지난 접속에서 못 끝낸 호스트 지시 (지난 접속이 약 3시간 전에 끝나며 닫혔다. 지금 지시 목록에는 없다):'), 'the header with the gap', n.block);
  ok(n.block.includes('- Luminous의 말 "@Gemini 구리 광석 10개 캐 와" — 그때 따름(그때 적힌 까닭: "구리부터 캔다")') && n.block.includes('- "/ai goal 나무 30" — 그때 미룸(그때 적힌 까닭: "곡괭이가 약해 미룸")')
    && n.block.includes('- Luminous의 말 "@Gemini 상자 하나 만들어 줘" — 그때 답하기 전'), 'the items: the host words / the /ai goal, the state then (the note said as the reason written then, or 답하기 전)', n.block);
  ok(n.block.includes('이어서 할지는 네가 정한다.') && n.block.includes('호스트에게 이어서 할지 물어라') && n.block.includes('order/orders 칸으로 바꿀 수 없다') && !n.block.includes('/ai goal로 준 목표가 먼저다'),
    'the closing words (not forced, the order fields cannot touch them); no host_goal line on host_said');

  ok(H([...base, R(6, 'plan_result', { result: 'accepted' })]).log.skipped_why === 'accepted', 'after an accepted answer: none');
  const dr = H([...base, R(6, 'plan_result', { result: 'dropped' })]);
  ok(dr.log.given && dr.block, 'after a dropped answer (stale + asked again, or refused + retry): given again');
  ok(H([...base, R(6, 'plan_result', { result: 'failed' })]).log.given && H([...base, R(6, 'plan_result', { result: 'failed' }), R(7, 'plan_result', { result: 'failed' })]).log.given,
    'after each failed: given again');
  ok(H([...base, R(6, 'plan_result', { result: 'dropped' }), R(7, 'plan_result', { result: 'failed' }), R(8, 'plan_result', { result: 'dropped' })]).log.skipped_why === 'plan_results_3',
    'three plan_result after E (mixed results): none (R1)');
  ok(H([...base, R(6, 'session_start', { sess: 's2' })]).log.given, 'one session_start after E (a new process, the common way): given');
  ok(H([...base, R(6, 'session_start', { sess: 's2' }), R(7, 'session_start', { sess: 's3' })]).log.skipped_why === 'joins_between', 'two session_start after E: none (a join came between)');
  // HEAD 결정 4: set-refused (the mod refused the goal set) does not use the hint up; talk-only and hold-refuse do
  const sr = H([...base, R(6, 'plan_result', { result: 'accepted', decision: 'set-refused' })]);
  ok(sr.log.given && sr.block, 'after an accepted set-refused (the goal refused): given again, like failed');
  ok(H([...base, R(6, 'plan_result', { result: 'accepted', decision: 'talk-only' })]).log.skipped_why === 'accepted' && H([...base, R(6, 'plan_result', { result: 'accepted', decision: 'hold-refuse' })]).log.skipped_why === 'accepted'
    && H([...base, R(6, 'plan_result', { result: 'accepted', decision: 'set' })]).log.skipped_why === 'accepted', 'talk-only, hold-refuse and a set use it up');
  ok(H([...base, R(6, 'plan_result', { result: 'accepted', decision: 'set-refused' }), R(7, 'plan_result', { result: 'accepted', decision: 'set-refused' }), R(8, 'plan_result', { result: 'accepted', decision: 'set-refused' })]).log.skipped_why === 'plan_results_3',
    'set-refused three times: the R1 cap ends it');
  ok(JSON.stringify(n.log.list) === JSON.stringify([{ text: '@gemini 구리 광석 10개 캐 와', was: '따름' }, { text: '/ai goal 나무 30', was: '미룸' }, { text: '@gemini 상자 하나 만들어 줘', was: '받음' }]),
    'the log names what went (HEAD 결정 2: the words normalized, the state then)', JSON.stringify(n.log.list));
  // 검수 볼 것 1 / 권고 4: a join whose memory failed to open leaves nothing (no close, no session_end; whether its failed
  // load wrote a session_start is not known). Fixed here as the code does now (not changed this time, impl.md):
  ok(H([...base, R(6, 'session_start', { sess: 's3' })], { nowSec: E5t + 5 * 3600 }).log.given, 'KNOWN HOLE (as now): J-1 ended (E), J0 failed to open its memory and left no record, J1 (a new process): J-1\'s instructions go as "the last join\'s"');
  ok(H([...base, R(6, 'session_start', { sess: 's2' }), R(7, 'session_start', { sess: 's3' })]).log.skipped_why === 'joins_between', '(the same with J0\'s session_start written: none)');
  ok(H(base, { nowSec: E5t + 73 * 3600 }).log.skipped_why === 'too_old' && H(base, { nowSec: E5t + 71 * 3600 }).log.given && H(base, { nowSec: E5t + 3 * 3600, maxGapHours: 2 }).log.skipped_why === 'too_old',
    'past maxGapHours (72 h, or as set): none');
  const again = H(base, { report: { wake: { trigger: 'host_said' }, state: { work: { host_orders: [{ id: 9, text: '@gemini  구리 광석 10개   캐 와', state: '받음', active: true }, { id: 8, text: '/ai goal 나무 30', state: '따름' }] } } } });
  ok(again.log.given && again.log.items === 1 && !again.block.includes('구리 광석') && !again.block.includes('나무 30') && again.block.includes('상자 하나'), 'the same words in the report now (SameWords): that item left out', again.block);
  const allAgain = H(base, { report: { wake: { trigger: 'host_said' }, state: { work: { host_orders: [{ text: '@Gemini 상자 하나 만들어 줘', active: true }, { text: '@Gemini 구리 광석 10개 캐 와' }, { text: '/ai goal 나무 30' }] } } } });
  ok(!allAgain.block && allAgain.log.skipped_why === 'all_given_again', 'every item given again: none');
  ok(H([R(1, 'session_start'), R(2, 'session_end', { closed: 0 })]).log.skipped_why === 'none_closed', 'nothing closed at E: none');
  // F4: J0 closed two, J1 (no call) ended with closed 0: J2 gets nothing of J0
  ok(H([...base, R(6, 'chat'), R(7, 'session_end', { closed: 0 })], { nowSec: T0 + 7 + 60 }).log.skipped_why === 'none_closed', 'J1 ended with nothing closed: J0\'s instructions are not "the last join\'s" (F4)');
  const two = H([...base, R(6, 'order', { atEnd: true, text: '@Gemini 철 캐 와', was: '따름', host: 'Luminous', note: '' }), R(7, 'session_end', { closed: 1 })], { nowSec: T0 + 7 + 3600 });
  ok(two.log.e === 7 && two.log.items === 1 && two.block.includes('철 캐 와') && !two.block.includes('구리 광석'), 'only the batch closed at E (after the boundary before it)', two.block);
  // HEAD 결정 2026-11-16 (검수 권고 5): no note → the state's own words, no written reason
  ok(two.block.includes('- Luminous의 말 "@Gemini 철 캐 와" — 그때 따름(하던 중)') && !two.block.includes('적힌 까닭'), 'no note: the state words (하던 중), no "적힌 까닭"', two.block);
  const askedNote = H([...base, R(6, 'order', { atEnd: true, text: '@Gemini 문 달아 줘', was: '받음', host: 'Luminous', note: '재료부터 볼게' }), R(7, 'session_end', { closed: 1 })], { nowSec: T0 + 7 + 3600 });
  ok(askedNote.block.includes('— 그때 답하기 전(그때 적힌 까닭: "재료부터 볼게")'), '받음 with a note: 답하기 전, the note as the reason written then', askedNote.block);
  ok(H([R(1, 'session_start'), { ...closes[0], sess: 's0' }, R(5, 'session_end')]).log.skipped_why === 'none_closed', 'a close of another sess is not E\'s');
  ok(H([R(1, 'session_start'), R(2, 'order', { text: 'x', was: '받음', now: '따름' }), R(5, 'session_end')]).log.skipped_why === 'none_closed', 'an order not closed by the join\'s end is not an item');
  const hg = H(base, { report: { wake: { trigger: 'host_goal' } } });
  ok(hg.block.endsWith('\n지금 호스트가 /ai goal로 준 목표가 먼저다.'), 'host_goal: the host\'s goal comes first (권고 4)');
  const soon = H(base, { nowSec: E5t + 180 });
  ok(soon.block.startsWith('지난 접속에서 못 끝낸 호스트 지시 (방금 다시 들어왔다(지난 접속이 3분 전에 끝남).'), 'within 10 minutes: 방금 다시 들어왔다 (권고 9)', soon.block.split('\n')[0]);
  ok(H([R(1, 'session_start'), ...closes]).log.skipped_why === 'no_session_end' && lastJoinHint({}).log.skipped_why === 'no_session_end', 'no session_end: none');
  const long = H([R(1, 'session_start'), R(2, 'order', { atEnd: true, text: '가'.repeat(170), was: '따름', host: 'Luminous', note: '' }), R(5, 'session_end')]);
  ok(long.block.includes(`"${'가'.repeat(160)}…"`), 'words past 160 letters: cut, with …');
  // HEAD 결정 5: cut by code points, an emoji never split
  const emo = H([R(1, 'session_start'), R(2, 'order', { atEnd: true, text: `${'가'.repeat(159)}😀끝`, was: '따름', host: 'Luminous', note: '' }), R(5, 'session_end')]);
  ok(emo.block.includes(`"${'가'.repeat(159)}😀…"`) && !/[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]/.test(emo.block), 'an emoji at the 160th letter stays whole (no lone surrogate)');
  ok(cutText('😀😀😀', 2) === '😀😀…' && cutText('abc', 3) === 'abc' && cutText(null) === '', 'cutText: code points');
  ok(sameWords('  @Gemini   A  b ') === '@gemini a b', 'sameWords = AIHostOrders.SameWords');
  ok(H([R(1, 'session_start'), ...closes, R(5, 'session_end', { t: 0 })]).log.skipped_why === 'no_time', 'E without a time: none');
}

// ---------------------------------------------------------------- the fixture: a join that ended with three open instructions
const { game } = M.findGame(process.env.KG_DATA || undefined);
ok(!!game, 'game graph found (KG_DATA)');
if (!game) { console.log(`FAILED ${fails} of ${checks}`); process.exit(1); }
const TMP = fs.mkdtempSync(path.join(os.tmpdir(), 'lastjoin-test-'));
const ROOT = path.join(TMP, 'AIPlayers');
const T0 = Math.floor(Date.now() / 1000) - 3 * 3600 - 400;   // E ~3 h before the calls (the loop's deadline is from now)
const ln = (W, id, kind, play, o = {}) => JSON.stringify({ id, sess: o.sess || 's', t: T0 + play, play, world: W, char: 'gemini', kind, run: o.run ?? null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} });
const WHY = '접속이 끝나 지시 목록을 비움(left the hosted game)';
const CU = '@Gemini 구리 광석 10개 캐 와', BOX = '@Gemini 상자 하나 만들어 줘', WOOD = '/ai goal 나무(Wood) 3개';
// keep: the lines of the old records; end: the join-end records (the mod writes them whatever the switch)
function fixture(W, { withEnd = true, more = [], incomplete = false } = {}) {
  const L = (id, kind, play, o) => ({ id, line: ln(W, id, kind, play, o), end: false });
  const X = (id, kind, play, o) => ({ id, line: ln(W, id, kind, play, o), end: true });
  const rows = [
    L(1, 'session_start', 0, { d: { goal_runs: 0, play: 0, repaired: '' } }),
    L(2, 'chat', 50, { src: 'host', ents: ['player:Luminous'], d: { role: 'host', from: 'Luminous', text: CU, to: ['gemini'] } }),
    L(3, 'order', 60, { src: 'llm', ents: ['player:Luminous'], d: { text: CU, was: '받음', now: '따름', why: '구리부터 캔다', report: 3, trigger: 'host_said', host: 'Luminous' } }),
    L(4, 'plan_result', 60, { src: 'llm', d: { result: 'accepted', report: 3, trigger: 'host_said', decision: 'set', goal: 'gather CopperOre 10', why: '구리부터', say: '네', reason: '', secs: 3 } }),
    L(5, 'goal_start', 70, { run: 's.5', src: 'llm', ents: ['item:CopperOre'], d: { key: 'gather:CopperOre', count: 10, source: incomplete ? 'llm' : 'llm:gemini#3' } }),
    L(6, 'goal_end', 200, { run: 's.5', ents: ['item:CopperOre'], d: { run: 's.5', key: 'gather:CopperOre', item: 'CopperOre', count: 10, outcome: 'blocked', cls: '', cause: '막힘', start: incomplete ? undefined : 0, got: 3, secs: 130, downs: 0, down_by: [], area: 'Slime', source: 'llm', source_raw: 'llm:gemini#3', play0: 70, play1: 200 } }),
    L(7, 'chat', 280, { src: 'host', ents: ['player:Luminous'], d: { role: 'host', from: 'Luminous', text: BOX, to: ['gemini'] } }),
    X(8, 'order', 300, { ents: ['player:Luminous'], d: { text: CU, was: '따름', now: '접속끝', why: WHY, report: 3, trigger: 'session_end', host: 'Luminous', id: 1, note: '구리부터 캔다', ago_s: 240, last_report: 4 } }),
    X(9, 'order', 300, { ents: ['player:Luminous'], d: { text: BOX, was: '받음', now: '접속끝', why: WHY, report: 3, trigger: 'session_end', host: 'Luminous', id: 2, note: '', ago_s: 20, last_report: 4 } }),
    X(10, 'order', 300, { ents: ['player:Luminous'], d: { text: WOOD, was: '따름', now: '접속끝', why: WHY, report: 3, trigger: 'session_end', host: 'Luminous', id: 3, note: '호스트가 직접 목표로 걸었음', ago_s: 25, last_report: 4 } }),
    L(11, 'goal_end', 300, { run: 's.11', ents: ['item:Wood'], d: { run: 's.11', key: 'gather:Wood', item: 'Wood', count: 3, outcome: 'unknown', cls: '', cause: '접속 끊김·초기화로 목표의 끝을 보지 못함', got: -1, secs: 25, downs: 0, down_by: [], area: 'Slime', source: 'host', source_raw: 'host', play0: 275, play1: 300 } }),
    X(12, 'session_end', 301, { d: { reason: 'left the hosted game', last_report: 4, closed: 3, orders: [1, 2, 3] } }),   // the latest play (K1)
    ...more.map(([id, kind, play, o]) => L(id, kind, play, o)),
  ];
  const dir = path.join(ROOT, W, 'gemini');
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, 'events.jsonl'), rows.filter((r) => withEnd || !r.end).map((r) => r.line).join('\n') + '\n');
  fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: [], heldId: [] }));
  return dir;   // no exp_state.json: the play now is the index's maxPlay (K1 shows)
}
const append = (dir, W, id, kind, play, o) => fs.appendFileSync(path.join(dir, 'events.jsonl'), ln(W, id, kind, play, o) + '\n');

// ---------------------------------------------------------------- 2. MemIndex off: the join-end records are not there (K1)
console.log('2. the memory index, switch off');
const WA = 'a'.repeat(32), WB = 'b'.repeat(32);
const dA = fixture(WA, { withEnd: true }), dB = fixture(WB, { withEnd: false });
{
  const iA = new M.MemIndex(dA, game), iB = new M.MemIndex(dB, game);
  const cA = M.context({ root: ROOT, world: WA, member: 'gemini', game, index: iA, tile: null }), cB = M.context({ root: ROOT, world: WB, member: 'gemini', game, index: iB, tile: null });
  ok(iA.ev.length === iB.ev.length && iA.ids.size === iB.ids.size && iA.maxPlay === iB.maxPlay && iA.maxPlay === 300, 'off: the same events, ids and maxPlay (session_end\'s later play not taken)', `${iA.ev.length}/${iB.ev.length} ${iA.maxPlay}/${iB.maxPlay}`);
  ok(cA.play === cB.play && iA.hostName() === iB.hostName() && iA.hostName() === 'Luminous' && JSON.stringify([...iA.hostSeen]) === JSON.stringify([...iB.hostSeen])
    && JSON.stringify([...iA.byNamed.keys()]) === JSON.stringify([...iB.byNamed.keys()]) && JSON.stringify(cA.cond) === JSON.stringify(cB.cond), 'off: ctx.play, hostName, hostSeen, byNamed, the conditions the same (K1)');
  const strip = (s) => s.split(WA).join('W').split(WB).join('W');
  ok(strip(M.memoryIndex(cA)) === strip(M.memoryIndex(cB)), 'off: memoryIndex the same bytes');
  const qs = [[{ q: 'find', text: '구리' }], [{ q: 'find', text: '상자' }], [{ q: 'about', target: 'p:Luminous' }], [{ q: 'when', ago_min: [600, 0] }], [{ q: 'find', text: 'session' }], [{ q: 'find', text: '나무' }]];
  for (const q of qs) ok(strip(M.runQueries(cA, q).text) === strip(M.runQueries(cB, q).text), `off: recall ${JSON.stringify(q)} the same bytes`);
  ok(M.isJoinEnd({ kind: 'session_end' }) && M.isJoinEnd({ kind: 'order', d: { trigger: 'session_end' } }) && !M.isJoinEnd({ kind: 'order', d: { trigger: 'host_said' } }) && !M.isJoinEnd(null), 'isJoinEnd: session_end and the join-end close only');
  ok(new M.MemIndex(dA, game).joinEnd === false && new M.MemIndex(dA, game, {}).joinEnd === false, 'the default (every other maker of a MemIndex): off');
  // HEAD 결정 2 (검수 M2): what off left out is kept aside for the observation side, in the order read; the LLM path does not read it
  const fA = iA.filtered();
  ok(JSON.stringify(fA.map((e) => [e.id, e.kind, e.d?.now ?? null])) === JSON.stringify([[8, 'order', '접속끝'], [9, 'order', '접속끝'], [10, 'order', '접속끝'], [12, 'session_end', null]]) && iB.filtered().length === 0,
    'off: filtered() = the join-end events as read (raw, file order); none without them', JSON.stringify(fA.map((e) => e.id)));
  fA.length = 0; iA.refresh(); iA.refresh();
  ok(iA.filtered().length === 4, 'filtered() hands a copy; reading again adds nothing twice (one per id)');
  ok(strip(M.memoryIndex(M.context({ root: ROOT, world: WA, member: 'gemini', game, index: iA, tile: null }))) === strip(M.memoryIndex(cB)) && iA.ev.length === iB.ev.length,
    'off: after filtered() was read, the LLM path is still the same bytes as without the records');
  ok(M.isJoinEnd({ kind: 'order', d: { now: '접속끝' } }) && new M.MemIndex(dA, game, { joinEnd: true }).refresh().filtered().length === 0, 'an order now 접속끝 is a join-end record too; on: nothing left out');
}

// ---------------------------------------------------------------- 3. memgraph while on
console.log('3. the memory index, switch on');
{
  const iOn = new M.MemIndex(dA, game, { joinEnd: true });
  const c = M.context({ root: ROOT, world: WA, member: 'gemini', game, index: iOn, tile: null });
  ok(iOn.ev.length === 12 && iOn.maxPlay === 301 && iOn.ev.filter((r) => r.atEnd).length === 3, 'on: the closes and session_end are in');
  const box = M.runQueries(c, [{ q: 'find', text: '상자' }]).text;
  ok(box.includes(`"${BOX}"(Luminous가 실제로 한 말) 받음→접속끝 · 접속이 끝나 닫힘(left the hosted game)`) && !box.includes('의 해석: "접속이'), 'on: a close line says the join ended (the game\'s fact), no reading', box);
  const about = M.runQueries(c, [{ q: 'about', target: 'p:Luminous' }]).text;
  ok(about.includes(`"${BOX}"(Luminous가 실제로 한 말) · 받음→접속끝(접속이 끝나 닫힘)`) && !about.includes('해석: "접속이 끝나'), 'on: 부탁받은 일 — 받음→접속끝 with "(접속이 끝나 닫힘)", the close\'s why not shown as a reading (F2)', about);
  ok(about.includes('따름→접속끝(접속이 끝나 닫힘) · gemini의 해석: "구리부터 캔다"'), 'on: the reading of the follow stays (not the close\'s)', about);
  ok(about.includes('Luminous가 명령으로 건 목표 "나무(Wood) 3개"') && /나무\(Wood\) 3개" · 따름→접속끝\(접속이 끝나 닫힘\)[^\n]*결과: \[r:s\.11\]/.test(about), 'on: a /ai goal whose only record is the close links its host run (orderLinker first = the close)', about);
  const se = M.runQueries(c, [{ q: 'find', text: 'session' }]).text;
  ok(se.includes('접속 끝(left the hosted game) · 그때 열린 지시 3개를 닫음'), 'on: the session_end line', se);
  const wh = M.runQueries(c, [{ q: 'when', ago_min: [600, 0] }]).text;
  ok(!wh.includes('접속 끝(left'), 'on: when leaves session_end out, like session_start', wh);
}
// the same-sess re-join: an attempt of the next join (same sess) is no longer counted under the followed instruction
{
  const WC = 'c'.repeat(32);
  const dC = fixture(WC, { incomplete: true, more: [[13, 'goal_start', 400, { run: 's.13', src: 'llm', ents: ['item:TinOre'], d: { key: 'gather:TinOre', count: 5, source: 'llm' } }],
    [14, 'goal_end', 500, { run: 's.13', ents: ['item:TinOre'], d: { run: 's.13', key: 'gather:TinOre', item: 'TinOre', count: 5, outcome: 'completed', cls: '', cause: '', got: 5, secs: 100, downs: 0, down_by: [], area: 'Slime', source: 'llm', source_raw: 'llm:gemini#9', play0: 400, play1: 500 } }]] });
  // The raw candidate window still closes only when joinEnd is on. Recall also requires
  // a continuous visible history and an accepted step tied to the actual start.
  for (const joinEnd of [false, true]) {
    const index = new M.MemIndex(dC, game, { joinEnd });
    const ctx = M.context({ root: ROOT, world: WC, member: 'gemini', game, index, tile: null });
    const { byRun, byGroup } = M.orderChains(index);
    const key = 's|' + CU;
    ok(byRun.get('s.5')?.key === key && (joinEnd ? !byRun.has('s.13') : byRun.get('s.13')?.key === key)
      && byGroup.get(key)?.map(u => u.run).join() === (joinEnd ? 's.5' : 's.5,s.13'), `orderChains: joinEnd=${joinEnd} controls the raw follow span`);
    const about = M.runQuery(ctx, { q: 'about', target: 'p:Luminous' });
    ok(!about.err && about.text.includes(CU) && !about.text.includes('따르는 동안 이어 세운 목표')
      && !about.text.includes('r:s.13') && !about.text.includes('결과: [r:s.5]'), `incomplete history: joinEnd=${joinEnd} claims neither attempt`, about.text);
    for (const [item, run, amount] of [['CopperOre', 's.5', '3/10'], ['TinOre', 's.13', '5/5']]) {
      const result = M.runQuery(ctx, { q: 'goal', key: 'g:gather:' + item });
      ok(!result.err && result.text.includes('[r:' + run + ']') && !result.text.includes(amount) && !result.text.includes('· 지시 '),
        `incomplete history: joinEnd=${joinEnd} retains ${item} without claiming a gain or an instruction`, result.text);
    }
  }
}

// ---------------------------------------------------------------- 4. plan.mjs
console.log('4. plan.mjs');
const briefRaw = fs.readFileSync(path.join(BR, 'brief.md'), 'utf8').replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, '$1').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, '');
const LOGS = path.join(TMP, 'logs'); fs.mkdirSync(LOGS);
const REPORT = {
  wake: { trigger: 'host_said' },
  timeline: [{ kind: 'chat', from: 'Luminous', to: 'Gemini', host: true, new: true, ago_s: 0, text: '@Gemini 하던 거 이어서 해' }],
  state: { work: { host_orders: [{ id: 4, text: '@Gemini 하던 거 이어서 해', ago_s: 1, state: '받음', active: true }] }, body: { me: { tile: '0,0' } } },
};
const cfgOf = () => ({ aiPlayers: ROOT, memoryIndex: true, recall: true, recallBudget: { gemini: 2 }, prefetchTtlMin: 30 });
// one plan, its calls: the first CLI call asks recall (find, about the host, when), the second holds
function rig(create, extra = {}, { front = true } = {}) {
  const turns = [], logs = [];
  let k = 0;
  const fake = async (m, brief, turn) => {
    turns.push(brief + '\n=====\n' + turn);
    const id = Number((turn.match(/보고 번호 (\d+)/) || [])[1] || 0);
    return { ok: true, text: JSON.stringify(k++ % 2 === 0
      ? { decision: 'recall', for: { report: id, goal_rev: 1 }, recall: [{ q: 'find', text: '구리' }, { q: 'about', target: 'p:Luminous' }, { q: 'when', ago_min: [600, 0] }], why: 'look' }
      : { decision: 'hold', for: { report: id, goal_rev: 1 } }), ms: 1, detail: '' };
  };
  const plan = create({ MEMBERS: { gemini: { cli: 'codex', name: 'Gemini' } }, cfg: cfgOf(), SEATS: {}, VIA_CLI: {},
    call: fake, FAKE_CHAT: fake,
    adapters: {}, game, briefFor: () => briefRaw.split('{{name}}').join('Gemini'), busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 0 }) },
    log: (o) => logs.push(o), recallLog: () => {}, lat: { gemini: [] }, p90Sec: () => 10, DEADLINE_SEC: 120, selector: createSelector({ game, briefRaw, cfg: {} }),
    ...(front ? { front: F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => ({ ok: true, pPast: 0.9, pGame: 0, ms: 1, ps: { past: 0.9 } }), call: async () => ({ ok: true, text: JSON.stringify({ decision: 'recall', recall: [{ q: 'find', text: '상자' }, { q: 'about', target: 'p:Luminous' }], why: 'w' }), ms: 5, err: '' }) }) } : {}),
    ...extra });
  return { turns, logs, call: (W, id, report = REPORT) => plan({ member: 'gemini', world: W, report_id: id, goal_rev: 1, report, vitals_facts: vitalsFrom(report) }, Date.now()) };
}
const strip = (a) => a.map((s) => s.split(WA).join('W').split(WB).join('W'));
const OFF = { lastJoin: { on: () => false, maxGapHours: () => 72 } };
{
  const { createPlan } = await import('../plan.mjs');
  const a = rig(createPlan, OFF), b = rig(createPlan, OFF), b0 = rig(createPlan, {});
  await a.call(WA, 10); await a.call(WA, 11, { ...REPORT, wake: { trigger: 'periodic' } });
  await b.call(WB, 10); await b.call(WB, 11, { ...REPORT, wake: { trigger: 'periodic' } });
  await b0.call(WB, 10); await b0.call(WB, 11, { ...REPORT, wake: { trigger: 'periodic' } });
  ok(a.turns.length === 4 && a.turns[1].includes('(1) {"q":"find","text":"구리"}'), 'off: the calls ran with recall results (find, about, when) and the front block', a.turns.length);
  ok(a.turns[1].includes('결과: [r:s.5] gather:구리 광석×10 → 막힘 3/10'), 'off: sourced start and inventory baseline preserve the old copper result');
  ok(JSON.stringify(strip(a.turns)) === JSON.stringify(strip(b.turns)), 'F1 off: with the join-end records = without them, byte for byte (brief, turn, recall, front, memoryIndex)');
  ok(JSON.stringify(strip(b0.turns)) === JSON.stringify(strip(b.turns)), 'off: lastJoin absent = lastJoin off');
  ok(a.logs.every((o) => !('last_join' in o)) && !a.turns.some((t) => t.includes('지난 접속에서 못 끝낸')), 'off: no block, no last_join field in the plan log');
  ok(!/^import[^\n]*lastjoin/m.test(fs.readFileSync(path.join(BR, 'plan.mjs'), 'utf8')), 'off: plan.mjs has no static import of lastjoin.mjs (imported only while on)');

  // the regression: plan.mjs and memgraph.mjs before this feature on the old records
  let basePlan = '', baseMem = '';
  try { basePlan = execFileSync('git', ['show', `${BASE}:Tools/ai-bridge/plan.mjs`], { cwd: BR, encoding: 'utf8' }); baseMem = execFileSync('git', ['show', `${BASE}:Tools/ai-bridge/memgraph.mjs`], { cwd: BR, encoding: 'utf8' }); } catch { /* no git object */ }
  if (!basePlan || !baseMem) ok(true, `base comparison skipped (${BASE} not in this repository)`);
  else {
    const fp = path.join(BR, `plan-lj-base-${process.pid}.tmp.mjs`), fm = path.join(BR, `memgraph-lj-base-${process.pid}.tmp.mjs`);
    fs.writeFileSync(fm, baseMem);
    fs.writeFileSync(fp, basePlan
      .replace('const baseTurn = reportTurn(turnBody, { index, prefetched, searchNote, facts, lead, numberLast });', `
        const { createItemNames } = await import('./item-names.mjs');
        const itemNames = createItemNames(game);
        const display = itemNames.translateText;
        brief = display(brief, { protectQuotes: false });
        const baseTurn = reportTurn(turnBody, { index: display(index), prefetched: display(prefetched), searchNote,
          facts: display(facts), lead: display(lead, { protectQuotes: false }), numberLast });`)
      .replace('await recallLoop({', 'await recallLoop({ itemNames,')
      .replace("from './memgraph.mjs'", `from './${path.basename(fm)}'`)
      .replace(', errLimit', '')
      .replace('report.me?.tile', 'report.state?.body?.me?.tile')
      .replaceAll('report.trigger', 'report.wake?.trigger')
      .replace('report, recallOk: frontRecall })', 'report, vitalsFacts: body.vitals_facts, recallOk: frontRecall })')
      .replace('mem: ctx, nowSec: recvAt / 1000 })', 'mem: ctx, nowSec: recvAt / 1000, vitalsFacts: body.vitals_facts })'));
    try {
      const { createPlan: createBase } = await import(pathToFileURL(fp).href);
      const old = rig(createBase, {});
      await old.call(WB, 10); await old.call(WB, 11, { ...REPORT, wake: { trigger: 'periodic' } });
      ok(JSON.stringify(strip(old.turns)) === JSON.stringify(strip(b.turns)), `regression: the ${BASE} plan.mjs + memgraph.mjs on the old records = this one off, byte for byte`);
      const oldA = rig(createBase, {});
      await oldA.call(WA, 10); await oldA.call(WA, 11, { ...REPORT, wake: { trigger: 'periodic' } });
      ok(oldA.turns.length === 4, `(for the record: the ${BASE} code reading the new records ${JSON.stringify(strip(oldA.turns)) === JSON.stringify(strip(a.turns)) ? 'gives the same' : 'differs — which is why the switch leaves them out'})`);
    } finally { fs.rmSync(fp, { force: true }); fs.rmSync(fm, { force: true }); }
  }

  // on: the block in the first call, again after a dropped answer, gone after an accepted one
  const WD = 'd'.repeat(32), dD = fixture(WD, { withEnd: true });
  const ON = { lastJoin: { on: () => true, maxGapHours: () => 72 } };
  const on = rig(createPlan, ON, { front: false });
  await on.call(WD, 20);
  const block = '지난 접속에서 못 끝낸 호스트 지시 (지난 접속이 약 3시간 전에 끝나며 닫혔다. 지금 지시 목록에는 없다):';
  ok(on.turns[0].includes(block) && on.turns[0].includes(`- Luminous의 말 "${CU}" — 그때 따름(그때 적힌 까닭: "구리부터 캔다")`) && on.turns[0].includes(`- Luminous의 말 "${BOX}" — 그때 답하기 전`) && on.turns[0].includes(`- "${WOOD}" — 그때 따름(그때 적힌 까닭: "호스트가 직접 목표로 걸었음")`),
    'on: the first call\'s turn has the block with the three instructions', on.turns[0].slice(-1500));
  ok(on.logs[0].last_join && on.logs[0].last_join.given === true && on.logs[0].last_join.e === 12 && on.logs[0].last_join.items === 3
    && JSON.stringify(on.logs[0].last_join.list) === JSON.stringify([{ text: sameWords(CU), was: '따름' }, { text: sameWords(BOX), was: '받음' }, { text: sameWords(WOOD), was: '따름' }]), 'on: plan log last_join {e, items, given, list (the words, the state then)}', JSON.stringify(on.logs[0].last_join));
  const tail = on.turns[0].slice(on.turns[0].indexOf(block));
  ok(tail.indexOf('이번 판단의 기억 찾아보기') > 0 || tail.indexOf('이번 판단에는 기억 찾아보기') > 0, 'on: the block sits with the prefetched blocks, before the search note');
  append(dD, WD, 13, 'plan_result', 302, { d: { result: 'dropped', report: 20, trigger: 'host_said', decision: 'hold', goal: '', why: '', say: '', reason: 'stale', secs: 2 } });
  await on.call(WD, 21);
  ok(on.turns.at(-2).includes(block) && on.logs.at(-1).last_join.given, 'on: after a dropped answer the asked-again call has the block (F3)');
  append(dD, WD, 14, 'plan_result', 303, { src: 'llm', d: { result: 'accepted', report: 21, trigger: 'host_said', decision: 'hold', goal: '', why: '', say: '', reason: '', secs: 2 } });
  await on.call(WD, 22, { ...REPORT, wake: { trigger: 'periodic' } });
  ok(!on.turns.at(-2).includes('지난 접속에서 못 끝낸') && on.logs.at(-1).last_join.given === false && on.logs.at(-1).last_join.skipped_why === 'accepted', 'on: after an accepted answer, no block (skipped_why accepted)');
  // no memory context: logged
  const nc = rig(createPlan, ON, { front: false });
  await nc.call('not-a-world', 30);
  ok(nc.logs[0].last_join && nc.logs[0].last_join.skipped_why === 'no_ctx' && !nc.turns[0].includes('지난 접속에서'), 'on, no memory context: skipped_why no_ctx (권고 6)');

  // K2: flipping the switch rebuilds the index of that member only; back off = the off bytes again
  let sw = false;
  const flip = rig(createPlan, { lastJoin: { on: () => sw, maxGapHours: () => 72 } }, { front: false });
  const offRef = rig(createPlan, OFF, { front: false });
  const WE = 'e'.repeat(32); fixture(WE, { withEnd: true });
  for (let i = 0; i < 3; i++) await offRef.call(WE, 40);   // the same history of calls (the selector keeps a little per member)
  await flip.call(WE, 40);
  sw = true; await flip.call(WE, 40);
  sw = false; await flip.call(WE, 40);
  const fT = flip.turns, oT = offRef.turns;
  ok(fT[0] === oT[0] && fT[1] === oT[1], 'K2: off first = the off reference');
  ok(fT[2].includes('지난 접속에서 못 끝낸') && flip.logs[1].last_join?.given, 'K2: switched on: the index is built again with the records in, the block given');
  ok(fT[4] === oT[4] && fT[5] === oT[5] && !('last_join' in flip.logs[2]), 'K2: switched off again: the old index dropped, the bytes of off again');
  const { createMemoryOpener } = await import('../memctx.mjs');
  const open = createMemoryOpener(), request = { root: ROOT, world: WE, member: 'gemini', game };
  const initial = open(request).idx, same = open(request).idx, toggled = open({ ...request, joinEnd: true }).idx;
  ok(initial === same && toggled !== initial && open(request).idx !== initial, 'K2: reuse the incremental index until the switch changes; toggling back builds a fresh one');
}

fs.rmSync(TMP, { recursive: true, force: true });
console.log(fails ? `FAILED ${fails} of ${checks}` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
