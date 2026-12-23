// Offline tests of recall-loop.mjs (design 7.1-5): a fake chat and a fake clock drive the loop through every case.
// Run: node test/recall-loop.test.mjs
import { recallLoop, composeTurn, recallSummary, PrefetchStore, CAP_WORDS, firstJson } from '../recall-loop.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

// fake clock and chat: each scripted answer takes `secs` of fake time
function rig(script, { start = 0, recvAt = start } = {}) {
  let t = start;
  const seen = [];
  const chat = async (turn, timeoutSec) => {
    const step = script[Math.min(seen.length, script.length - 1)];
    seen.push({ turn, timeoutSec });
    // the call honours its limit like run.mjs: past it the process is killed
    const kill = timeoutSec * 1000, took = Math.min((step.secs ?? 5) * 1000, kill);
    t += took;
    if ((step.secs ?? 5) * 1000 > kill) return { ok: false, text: '', ms: took, detail: 'exit=-2 (timeout)' };
    if (step.fail) return { ok: false, text: '', ms: took, detail: step.fail };
    return { ok: true, text: typeof step.a === 'string' ? step.a : JSON.stringify(step.a), ms: took, usage: { input: turn.length, output: 10 } };
  };
  const runs = [];
  const runQueries = (qs, o) => { runs.push(qs); return { text: `RESULT(${JSON.stringify(qs).slice(0, 60)})`, log: (Array.isArray(qs) ? qs : []).slice(0, o?.maxQ ?? 3).map((q) => ({ q: q?.q, target: q?.target ?? null, hits: 2, chars: 30 })) }; };
  return { chat, runQueries, now: () => t, seen, runs, recvAt, advance: (ms) => { t += ms; } };
}
const FOR = { report: 7, goal_rev: 3 };
const SET = { decision: 'set', for: FOR, goal: { do: 'explore' }, why: 'x' };
const REC = (n = 1) => ({ decision: 'recall', for: FOR, recall: Array.from({ length: n }, (_, i) => ({ q: 'about', target: `o:30${i}` })), why: 'look' });
const go = (r, o = {}) => recallLoop({ chat: r.chat, runQueries: r.runQueries, baseTurn: 'BASE', recvAt: r.recvAt, now: r.now, p90Sec: 6, ...o });

console.log('recall -> set');
{ const r = rig([{ a: REC() }, { a: SET }]); const o = await go(r);
  ok(o.answer?.decision === 'set' && o.calls.length === 2 && o.searches === 1, `2 calls, 1 search (${o.calls.length}, ${o.searches})`);
  ok(!('recall' in o.answer) && !('prefetch' in o.answer), 'answer to the mod has no recall/prefetch');
  ok(r.seen[1].turn.includes('검색 결과:') && r.seen[1].turn.includes('남은 검색: 1번'), 'second call carries the results and the searches left'); }

console.log('recall -> recall -> set');
{ const r = rig([{ a: REC() }, { a: REC() }, { a: SET }]); const o = await go(r);
  ok(o.answer?.decision === 'set' && o.calls.length === 3 && o.searches === 2, `3 calls, 2 searches (${o.calls.length}, ${o.searches})`);
  ok(r.seen[2].turn.includes('(1/2)') && r.seen[2].turn.includes('(2/2)'), 'both searches shown in the last call'); }

console.log('over the cap -> "answer now" -> set; again recall -> parse');
{ const r = rig([{ a: REC() }, { a: REC() }, { a: REC() }, { a: SET }]); const o = await go(r);
  ok(o.answer?.decision === 'set' && o.calls.length === 4 && o.searches === 2 && r.runs.length === 2, `4 calls, the 3rd recall ran no queries (${o.calls.length}, runs ${r.runs.length})`);
  ok(r.seen[3].turn.includes('검색은 더 할 수 없다') && r.seen[3].turn.includes(CAP_WORDS), 'the extra call says no more searches');
  const r2 = rig([{ a: REC() }, { a: REC() }, { a: REC() }, { a: REC() }]); const o2 = await go(r2);
  ok(o2.error === 'parse' && o2.capHit && o2.detail.includes(CAP_WORDS) && !/["]/.test(o2.detail), `then recall again -> parse, plain detail (${o2.detail})`);
  ok(o2.calls.length === 4 && r2.runs.length === 2, 'no new loop: 4 calls, 2 searches');
  const r3 = rig([{ a: REC() }, { a: SET }]); const o3 = await go(r3, { noSearch: true });
  ok(o3.answer?.decision === 'set' && r3.runs.length === 0 && o3.calls.length === 2, "the mod's retry after the cap: 0 searches (asked to answer now)"); }

console.log('30 s window, too little time');
{ const r = rig([{ a: REC(), secs: 31 }, { a: SET }]); const o = await go(r);
  ok(r.runs.length === 0 && o.answer?.decision === 'set', 'first answer after 31 s: no search, asked to answer now');
  ok(r.seen[1].turn.includes('오래되어'), 'the reason is said');
  const r2 = rig([{ a: REC(), secs: 5 }, { a: SET }], { start: 0, recvAt: -95000 }); const o2 = await go(r2, { searchWindowMs: 200000 });
  ok(r2.runs.length === 0 && r2.seen[1].turn.includes('남은 시간이 모자라'), 'little time left: no search');
  ok(o2.answer?.decision === 'set', 'and still an answer'); }

console.log('per-call limits, a long check before the first call');
{ const r = rig([{ a: REC(), secs: 10 }, { a: SET }]); await go(r, { p90Sec: 10 });
  ok(r.seen[0].timeoutSec === 90, `first call: min(90, 120 - room) = 90 (${r.seen[0].timeoutSec})`);
  ok(r.seen[1].timeoutSec <= 120 - 10 - 3 && r.seen[1].timeoutSec >= 80, `second call gets the time left (${r.seen[1].timeoutSec})`);
  const late = rig([{ a: SET }], { start: 0, recvAt: -50000 }); await go(late, { p90Sec: 10 });
  ok(late.seen[0].timeoutSec === 120 - 50 - 20, `45-50 s of checks first: the first call gets ${late.seen[0].timeoutSec} s (deadline from the request)`);
  const none = rig([{ a: SET }], { start: 0, recvAt: -115000 }); const o = await go(none);
  ok(o.error === 'timeout' && none.seen.length === 0 && o.deadlineHit, 'under 8 s left: no call, timeout'); }

console.log('제련 겹침 커밋 B: a slow member\'s first call is not cut for a search it has no time for (design 6장)');
{ const g = rig([{ a: SET }]); const o = await go(g, { p90Sec: 73 });
  ok(g.seen[0].timeoutSec === 90 && g.seen[0].turn.includes('남은 시간이 모자라 검색은 더 할 수 없다.') && o.answer?.decision === 'set',
    `p90 73, deadline 120: the first call gets min(maxCallSec 90, 120 - 3) = ${g.seen[0].timeoutSec} s, marked the last (no search) — was 120 - 3 - 83 = 37 s`);
  const g2 = rig([{ a: SET }]); await go(g2, { p90Sec: 73, maxCallSec: 120 });
  ok(g2.seen[0].timeoutSec >= 100, `with a per-call cap of 120 the first call gets ${g2.seen[0].timeoutSec} s (≥ 100)`);
  const g3 = rig([{ a: REC() }]); const o3 = await go(g3, { p90Sec: 73 });
  ok(o3.error === 'parse' && g3.seen.length === 1 && o3.searches === 0, 'a recall in that last call is a parse error (no search, no second call)');
  const f = rig([{ a: REC(), secs: 10 }, { a: SET }]); const of = await go(f, { p90Sec: 10 });
  ok(f.seen[0].timeoutSec === 90 && !f.seen[0].turn.includes('남은 시간이 모자라') && of.searches === 1, 'p90 10: as before (90 s, the search allowed)'); }

console.log('slow CLI: the deadline holds');
{ // every combination: checks before the first call 0..110 s, answers at 10..150% of the limit, p90 1..40 s
  let worst = 0, under8 = 0, runs = 0;
  for (const pre of [0, 20, 45, 80, 110]) for (const frac of [0.1, 0.5, 0.99, 1.5]) for (const p90 of [1, 10, 40]) {
    const script = [0, 1, 2, 3].map(() => ({ a: REC(), secs: 0 }));
    const r = rig(script, { start: 0, recvAt: -pre * 1000 });
    const chat = (turn, s) => { script[r.seen.length] = { a: r.seen.length < 3 ? REC() : SET, secs: s * frac }; return r.chat(turn, s); };
    await recallLoop({ chat, runQueries: r.runQueries, baseTurn: 'B', recvAt: r.recvAt, now: r.now, p90Sec: p90 });
    worst = Math.max(worst, r.now() - r.recvAt); under8 += r.seen.filter((c) => c.timeoutSec < 8).length; runs++;
  }
  ok(worst <= 120000, `${runs} combinations: the decision always ends within 120 s (latest ${(worst / 1000).toFixed(1)} s, review 14)`);
  ok(under8 === 0, 'no call under 8 s in any of them'); }

console.log('usage per call, the real reason in the parse detail, the first turn says the searches');
{ const r = rig([{ a: REC() }, { a: SET }]); const o = await go(r);
  ok(o.calls.every((c) => c.usage && c.usage.input > 0) && o.calls.length === 2, 'each call keeps its usage (review 3)');
  const { usageSum } = await import('../recall-loop.mjs');
  const u = usageSum(o.calls); ok(u.input === o.calls[0].usage.input + o.calls[1].usage.input && u.output === 20, `usageSum adds the calls (${JSON.stringify(u)})`);
  const w = rig([{ a: REC(), secs: 31 }, { a: REC() }]); const ow = await go(w);
  ok(ow.error === 'parse' && /오래되어/.test(ow.detail) && !ow.capHit, `after the 30 s window the detail says so, no cap (review 11): ${ow.detail}`);
  const n = rig([{ a: REC() }, { a: REC() }]); const on = await go(n, { noSearch: true, noSearchWhy: '기억을 읽을 수 없어' });
  ok(on.error === 'parse' && /기억을 읽을 수 없어/.test(on.detail) && !on.capHit && n.runs.length === 0, `no memory: its own reason, no cap (${on.detail})`);
  const { reportTurn } = await import('../recall-loop.mjs');
  ok(reportTurn({ report_id: 1, goal_rev: 2, report: {} }, { searchNote: '이번 판단의 검색: 최대 1번' }).includes('최대 1번'), 'the first turn can say the searches of this decision (review 12)');
  // plan-cache (검수 1 F4): the report-number line exactly once — first by default, next to last with numberLast
  const b = { report_id: 7, goal_rev: 3, report: { wake: { trigger: 'x' } } }, num = '보고 번호 7, 목표 수정 번호 3.';
  const t0 = reportTurn(b, { searchNote: 'n' }), t1 = reportTurn(b, { searchNote: 'n', lead: '## 이번 보고에 맞춰 붙인 부분\nL', numberLast: true });
  const once = (t) => t.split('보고 번호 ').length === 2;
  ok(once(t0) && t0.startsWith(num) && once(t1) && t1.split('\n').at(-2) === num && t1.startsWith('## 이번 보고에 맞춰 붙인 부분\nL\n\n이번 구간 보고(JSON):'), 'reportTurn: the report-number line once — first by default; with numberLast (and a lead) next to last, the lead first');
  ok(t1.split('\n').slice(0, -2).every((l) => !l.startsWith('보고 번호')) && reportTurn(b, { searchNote: 'n', numberLast: true }).split('보고 번호 ').length === 2, 'reportTurn numberLast: no number line anywhere before the end, with or without a lead');
  // Only a nonempty equipment list requests a judgment, including older mixed reports.
  const FORL = '답은 JSON 하나만. "for"에는 {"report": 7, "goal_rev": 3}를 그대로 넣는다.';
  const GEARL = '이번 보고에 tidy_ask가 있으니 답에 "gear"(tidy_ask.gear의 u번호마다 keep|share|unused)도 넣는다.';
  const T = (tidy_ask, o = {}) => reportTurn({ report_id: 7, goal_rev: 3, report: { wake: { trigger: 'plan_done' }, ...(tidy_ask === undefined ? {} : { state: { body: { tidy_ask } } }) } }, o);
  const last2 = (t) => t.split('\n').slice(-2);
  const how = 'h';
  const tb = T({ how, bag: 'Torch 12', soon: 'PlayerGrave 1', gear: ['u1 WoodMiningPick'] });
  ok(last2(tb)[0] === FORL && last2(tb)[1] === GEARL && !tb.includes('"lock"'), 'legacy mixed report requests gear only');
  for (const input of [{ bag: 'Torch 12' }, { soon: 'PlayerGrave 1' }, { bag: 'Torch 12', gear: [] }, { gear: 'u1' }])
    ok(T(input).endsWith(FORL) && !T(input).includes('"lock"'), 'no gear array entries: no reminder');
  ok(last2(T({ how, gear: ['u1 WoodMiningPick', 'u2 CopperSword'] }))[1] === GEARL, 'tidy_ask gear only: the gear half only');
  ok(last2(T({ how, bag: 'Torch 12', gear: ['u1'] }, { numberLast: true, searchNote: 'n', lead: 'L' })).join('\n') === FORL + '\n' + GEARL, 'with numberLast / lead too: still the last line, after the "for" line');
  // absent: the very bytes of the turn before this change (90018423 reportTurn, written out here)
  const oldTurn = (rep, searchNote) => ['보고 번호 7, 목표 수정 번호 3.', '이번 구간 보고(JSON):', JSON.stringify(rep), '', searchNote, '', FORL].join('\n');
  const repNo = { wake: { trigger: 'plan_done' } };
  ok(T(undefined, { searchNote: 'n' }) === oldTurn(repNo, 'n'), 'no tidy_ask: the turn is byte for byte the old one (nothing added)');
  ok(T({ how }, { searchNote: 'n' }) === oldTurn({ wake: { trigger: 'plan_done' }, state: { body: { tidy_ask: { how } } } }, 'n') && T({ how, gear: [] }, { searchNote: 'n' }).endsWith(FORL), 'tidy_ask with neither bag / soon nor gear: nothing added either');
  ok(!tb.slice(0, -GEARL.length).includes('이번 보고에 tidy_ask가 있으니'), 'the line once, only at the end'); }

console.log('bad queries, 4 queries, recall with goal, empty recall, no for');
{ const r = rig([{ a: { decision: 'recall', for: FOR, recall: [] } }, { a: SET }]); const o = await go(r);
  ok(r.runs.length === 1 && o.searches === 1, 'empty recall counts as a search (usage shown in the result)');
  const r4 = rig([{ a: REC(4) }, { a: SET }]); await go(r4);
  ok(r4.runs[0].length === 4, 'the 4 queries go to runQueries (it runs 3 and says so)');
  const rg = rig([{ a: { ...REC(), goal: { do: 'explore' } } }, { a: SET }]); const og = await go(rg);
  ok(rg.runs.length === 1 && og.answer?.decision === 'set', 'recall with a goal: the recall goes first');
  const nf = rig([{ a: { decision: 'set', goal: { do: 'explore' } } }]); const on = await go(nf);
  ok(on.answer && !on.answer.for, 'an answer without for passes through (the mod rejects it)');
  const bad = rig([{ a: 'no json here' }]); const ob = await go(bad);
  ok(ob.answer === null && !ob.error, 'no JSON: answer null (the bridge reports parse)'); }

console.log('prefetch');
{ const r = rig([{ a: { ...SET, prefetch: [{ q: 'near', place: 'here' }, { q: 'a' }, { q: 'b' }, { q: 'c' }] } }]); const o = await go(r);
  ok(o.prefetch?.length === 3 && !('prefetch' in o.answer), 'prefetch carried apart, 3 at most, not in the answer');
  let t = 0; const st = new PrefetchStore(30 * 60000, () => t);
  st.put('w/claude', o.prefetch);
  const p1 = st.take('w/claude'); const p2 = st.take('w/claude');
  ok(p1 && !p2, 'used once: the second request does not get it again (R2-1)');
  st.giveBack('w/claude', p1); ok(st.take('w/claude') === p1, 'given back when the request ended before any CLI call');
  st.put('w/claude', o.prefetch); t += 31 * 60000; ok(st.take('w/claude') === null, 'dropped after 30 min'); }

console.log('abort, two members');
{ let gone = false;
  const r = rig([{ a: REC(), secs: 5 }, { a: SET }]);
  const chat = async (turn, s) => { const x = await r.chat(turn, s); gone = true; return x; };
  const o = await recallLoop({ chat, runQueries: r.runQueries, baseTurn: 'B', recvAt: 0, now: r.now, aborted: () => gone });
  ok(o.error === 'aborted' && r.seen.length === 1 && r.runs.length === 0, 'closed after the first call: stops, no search, no second call');
  const A = rig([{ a: REC(), secs: 5 }, { a: SET }]), B = rig([{ a: REC(), secs: 5 }, { a: SET }]);
  let goneA = false;
  const [oa, ob] = await Promise.all([
    recallLoop({ chat: async (t, s) => { const x = await A.chat(t, s); goneA = true; return x; }, runQueries: A.runQueries, baseTurn: 'A', recvAt: 0, now: A.now, aborted: () => goneA }),
    recallLoop({ chat: B.chat, runQueries: B.runQueries, baseTurn: 'B', recvAt: 0, now: B.now, aborted: () => false }),
  ]);
  ok(oa.error === 'aborted' && ob.answer?.decision === 'set', 'two members: one closes, the other finishes'); }

console.log('summary for the mod');
{ const s = recallSummary([{ log: [{ q: 'about', target: 'o:3050', hits: 3 }, { q: 'game', target: 'say "error": x', hits: 0, err: 'target' }] }], true);
  ok(!/["\\]/.test(s) && !/\berror\b|\banswer\b/i.test(s) && s.startsWith('미리 찾음'), `no quotes/keys (${s})`); }

console.log('compose');
{ const t = composeTurn('B', [{ request: [{ q: 'about' }], result: 'R' }], { searchesLeft: 1, budget: 2 });
  ok(t.startsWith('B') && t.includes('(1/2)') && t.includes('남은 검색: 1번'), 'the turn keeps the base and adds the search'); }

console.log('round sent flag and failRefs');
{ const rSent = rig([{ a: REC(), secs: 5 }, { a: SET, secs: 5 }]);
  const oSent = await recallLoop({
    chat: rSent.chat,
    runQueries: (qs) => ({ ...rSent.runQueries(qs), failRefs: [{ id: 77 }] }),
    baseTurn: 'B', recvAt: 0, now: rSent.now,
  });
  ok(oSent.rounds.length === 1 && oSent.rounds[0].sent === true && oSent.rounds[0].failRefs[0]?.id === 77,
    'completed recall round marks sent=true and keeps failRefs');
  let afterQuery = false;
  const rUnsent = rig([{ a: REC(), secs: 5 }, { a: SET, secs: 5 }]);
  const oUnsent = await recallLoop({
    chat: rUnsent.chat,
    runQueries: (qs) => { afterQuery = true; return { ...rUnsent.runQueries(qs), failRefs: [{ id: 88 }] }; },
    baseTurn: 'B', recvAt: 0, now: rUnsent.now, aborted: () => afterQuery,
  });
  ok(oUnsent.error === 'aborted' && oUnsent.rounds.length === 1 && oUnsent.rounds[0].sent === false && oUnsent.rounds[0].failRefs[0]?.id === 88,
    'aborted before next chat call keeps round.sent=false so unsent failRefs are excluded'); }

console.log('firstJson: multi-JSON self-correction and edge cases');
{
  const single = firstJson('```json\n{"decision":"set","for":{"report":1,"goal_rev":1},"goal":{"do":"explore"}}\n```');
  ok(single?.decision === 'set' && single.goal?.do === 'explore', 'single decision JSON returns normally');

  const claude57 = [
    '```json',
    '{"decision":"set","for":{"report":57,"goal_rev":4},"plan":[{"do":"store"},{"do":"explore"}],"why":"first"}',
    '```',
    'Wait — the store step requires being at the base, so I should return home first.',
    '```json',
    '{"decision":"set","for":{"report":57,"goal_rev":4},"plan":[{"do":"home"},{"do":"store"},{"do":"explore"}],"why":"fixed"}',
    '```',
  ].join('\n');
  const fixed = firstJson(claude57);
  ok(fixed?.decision === 'set' && fixed.why === 'fixed' && fixed.plan?.length === 3 && fixed.plan[0].do === 'home' && fixed.plan[1].do === 'store',
    'earlier set + self-correction prose + later set picks the later revised decision (Claude #57 pattern)');
  const r57 = rig([{ a: claude57 }]);
  const o57 = await go(r57);
  ok(o57.answer?.decision === 'set' && o57.answer.plan?.[0]?.do === 'home' && o57.calls.length === 1 && o57.searches === 0,
    'recallLoop picks the later self-corrected plan directly');

  const recallThenSet = '{"decision":"recall","for":{"report":7,"goal_rev":3},"recall":[{"q":"about","target":"o:300"}],"why":"check"}\nActually I already have enough info:\n{"decision":"set","for":{"report":7,"goal_rev":3},"goal":{"do":"home"},"why":"direct"}';
  const rts = firstJson(recallThenSet);
  ok(rts?.decision === 'set' && rts.goal?.do === 'home', 'earlier recall + later set picks the later set');
  const rRts = rig([{ a: recallThenSet }]);
  const oRts = await go(rRts);
  ok(oRts.answer?.decision === 'set' && oRts.searches === 0 && rRts.runs.length === 0,
    'recallLoop skips recall queries when the same reply self-corrects to set');

  const trailingTrunc = '{"decision":"set","for":{"report":7,"goal_rev":3},"goal":{"do":"home"},"why":"ok"}\nWait:\n{"decision":"set","for":{"report":7,"goal_rev":3},"goal":{"do":"store';
  const tt = firstJson(trailingTrunc);
  ok(tt?.decision === 'set' && tt.goal?.do === 'home', 'valid decision followed by truncated JSON keeps the valid earlier decision');

  const trailingBroken = '{"decision":"set","for":{"report":7,"goal_rev":3},"goal":{"do":"home"}}\n{"decision":"set", broken}';
  const tb = firstJson(trailingBroken);
  ok(tb?.decision === 'set' && tb.goal?.do === 'home', 'valid decision followed by malformed brace block keeps the valid earlier decision');

  const onlyTrunc = '{"decision":"set","for":{"report":7,"goal_rev":3},"goal":{"do":"explore';
  ok(firstJson(onlyTrunc) === null, 'single truncated decision JSON still returns null (does not extract nested for object)');

  const leadingBroken = 'Note {not valid json} then {"decision":"keep","for":{"report":7,"goal_rev":3},"why":"ok"}';
  const lb = firstJson(leadingBroken);
  ok(lb?.decision === 'keep' && lb.why === 'ok', 'leading malformed {broken} block is skipped to parse following valid JSON');

  const decisionThenExample = '{"decision":"set","for":{"report":7,"goal_rev":3},"goal":{"do":"home"}}\nExample note: {"do":"store","item":"Wood"}';
  const dte = firstJson(decisionThenExample);
  ok(dte?.decision === 'set' && dte.goal?.do === 'home', 'decision JSON followed by non-decision example keeps the decision JSON');

  const verdict = firstJson('{"verdict":"가능","can":"","why":"ok"}\n{"verdict":"불가능","why":"second"}');
  ok(verdict?.verdict === '가능' && verdict.why === 'ok', 'non-decision JSON (role-check verdict) keeps the first valid JSON');
  const items = firstJson('prefix {"items":[{"verdict":"일부","can":"농사","why":"a"}]} {"extra":true}');
  ok(Array.isArray(items?.items) && items.items[0]?.verdict === '일부', 'non-decision JSON (role-check items) keeps the first valid JSON');

  const withBraces = '{"decision":"set","for":{"report":7,"goal_rev":3},"say":"{안녕} \\"} 안쪽 {중괄호}","goal":{"do":"explore"}}';
  const wb = firstJson(withBraces);
  ok(wb?.decision === 'set' && wb.say === '{안녕} "} 안쪽 {중괄호}' && wb.goal?.do === 'explore',
    'JSON with { } and escaped quotes inside string literals parses cleanly');

  // BF-C8 regression tests: top-level array skipping, preserving backticks in string values, unmatched prose quotes
  const trailingArr = '{"decision":"set","for":{"report":7,"goal_rev":3},"goal":{"do":"home"}}\n[{"decision":"recall","recall":{"about":["x"]}}]';
  const ta = firstJson(trailingArr);
  ok(ta?.decision === 'set' && ta.goal?.do === 'home',
    'valid decision followed by top-level array keeps earlier decision and ignores recall inside array');

  const trailingTruncArr = '{"decision":"set","for":{"report":7,"goal_rev":3},"goal":{"do":"home"}}\n[{"decision":"recall"';
  const tta = firstJson(trailingTruncArr);
  ok(tta?.decision === 'set' && tta.goal?.do === 'home',
    'valid decision followed by truncated top-level array keeps earlier decision');

  const trailingTruncArrClosedObj = '{"decision":"set","for":{"report":7,"goal_rev":3},"goal":{"do":"home"}}\n[{"decision":"recall","recall":{"about":["x"]}}';
  const ttac = firstJson(trailingTruncArrClosedObj);
  ok(ttac?.decision === 'set' && ttac.goal?.do === 'home',
    'valid decision followed by unclosed array containing a closed object keeps earlier decision');

  const onlyArr = '[{"decision":"set","goal":{"do":"home"}}]';
  ok(firstJson(onlyArr) === null,
    'standalone top-level array returns null');

  const innerBackticks = '```json\n{"decision":"set","for":{"report":7,"goal_rev":3},"goal":{"do":"home"},"say":"예시: ```json\\n{\\"k\\":1}\\n```","why":"코드펜스 ``` 보존"}\n```';
  const ib = firstJson(innerBackticks);
  ok(ib?.decision === 'set' && ib.say === '예시: ```json\n{"k":1}\n```' && ib.why === '코드펜스 ``` 보존',
    'code fences inside JSON string values (say/why) are preserved intact');

  const unmatchedProseQuote = 'Wait — "home is better, I\'m heading back.\n{"decision":"set","for":{"report":7,"goal_rev":3},"goal":{"do":"home"},"why":"ok"}';
  const upq = firstJson(unmatchedProseQuote);
  ok(upq?.decision === 'set' && upq.goal?.do === 'home',
    'unmatched double quote in leading prose does not block extracting following decision JSON');

  const unmatchedMidQuote = '{"decision":"recall","for":{"report":7,"goal_rev":3},"recall":[]}\nWait — "actually I already know\n{"decision":"set","for":{"report":7,"goal_rev":3},"goal":{"do":"home"}}';
  const umq = firstJson(unmatchedMidQuote);
  ok(umq?.decision === 'set' && umq.goal?.do === 'home',
    'unmatched double quote between two JSON objects still extracts the later decision JSON');
}

console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
