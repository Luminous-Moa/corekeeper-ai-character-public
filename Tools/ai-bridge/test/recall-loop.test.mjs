// Offline tests of recall-loop.mjs: a fake chat drives the loop.
// Run: node test/recall-loop.test.mjs
import { recallLoop, reportTurn, recallSummary, usageSum, PrefetchStore, firstJson } from '../recall-loop.mjs';
import { PAGE_CHARS, fitRoom } from '../memquery.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

// fake chat: the scripted answers one after another. runQueries gives `size` characters a query, as much as fits
function rig(script, { size = 20 } = {}) {
  const seen = [], runs = [];
  const chat = async (turn, { followUp } = {}) => {
    const step = script[Math.min(seen.length, script.length - 1)];
    seen.push({ turn, followUp });
    return { ok: true, text: typeof step.a === 'string' ? step.a : JSON.stringify(step.a), ms: 1000, usage: step.usage || { input: 1000, output: 10 } };
  };
  const runQueries = (qs, { room }) => {
    runs.push(qs);
    const list = Array.isArray(qs) ? qs : [], fits = fitRoom(list.map((q) => ({ name: JSON.stringify(q), text: `R(${q.target})`.padEnd(size, '.') })), room);
    return { text: fits.map((f) => f.text).join('\n'), items: list.map((q, i) => ({ q, sent: fits[i].sent })), failRefs: [{ id: 77 }],
      log: list.map((q, i) => ({ q: q.q, target: q.target, hits: 2, ...(fits[i].sent ? {} : { sent: false }) })) };
  };
  return { chat, runQueries, seen, runs };
}
const FOR = { report: 7, goal_rev: 3 };
const SET = { decision: 'set', for: FOR, goal: { do: 'explore' }, why: 'x' };
const REC = (...targets) => ({ decision: 'recall', for: FOR, recall: targets.map((t) => (typeof t === 'object' ? t : { q: 'about', target: `o:${t}` })), why: 'look' });
const go = (r, o = {}) => recallLoop({ chat: r.chat, runQueries: r.runQueries, baseTurn: 'BASE', ...o });

console.log('it searches as many times and as many queries as asked');
{ const r = rig([{ a: REC(1, 2, 3, 4, 5) }, { a: REC(6) }, { a: REC(7) }, { a: REC(8) }, { a: REC(9) }, { a: REC(10) }, { a: { ...SET, prefetch: [1, 2, 3, 4].map((n) => ({ q: 'about', target: `o:${n}` })) } }]), o = await go(r);
  ok(o.answer?.decision === 'set' && o.searches === 6 && r.runs[0].length === 5 && o.end === 'answer', `6 searches, 5 queries in one (${o.searches}, ${r.runs[0].length})`);
  ok(o.prefetch.length === 4 && !('prefetch' in o.answer) && !('recall' in o.answer), 'the reservation is carried apart, all of it');
  ok(r.seen[6].turn.startsWith('BASE') && r.seen[6].turn.includes('R(o:1)') && r.seen[6].turn.includes('R(o:10)') && !r.seen[6].followUp.includes('R(o:9)') && r.seen[6].followUp.includes('R(o:10)'), 'the whole turn holds every result, the follow-up only the new one'); }

console.log('the same queries again end the search');
{ const r = rig([{ a: REC(1, 2) }, { a: REC(2) }, { a: REC({ target: 'o:1', q: 'about', page: 2 }) }, { a: REC(1) }, { a: REC(2, 1) }, { a: SET }]), o = await go(r);
  ok(o.answer?.decision === 'set' && o.end === 'repeat' && r.runs.length === 2, `another page is another query; two rounds of nothing new are the end (${o.end}, runs ${r.runs.length})`);
  ok(/이 질의의 결과는 위에 있다/.test(r.seen[2].followUp) && /^같은 질의가 이어져/.test(r.seen[5].followUp), 'told once, then asked to answer');
  const m = rig([{ a: REC(1) }, { a: REC(1) }, { a: REC(1, 2) }, { a: REC(2) }, { a: SET }]), om = await go(m);
  ok(om.end === 'answer' && JSON.stringify(m.runs.map((q) => q.map((x) => x.target))) === '[["o:1"],["o:2"]]' && m.seen[3].followUp.includes('이미 위에 있음: {"q":"about","target":"o:1"}'), 'a new query beside an old one: only the new one runs, and the count starts again');
  const p = rig([{ a: REC(1) }]), op = await go(p);
  ok(op.error === 'parse' && op.calls.length === 4 && !/["]/.test(op.detail), `a recall in the last call is a parse error in plain words (${op.detail})`); }

console.log('what fits in the conversation');
{ const used = (n) => ({ input: n, output: 0 }), r = rig([{ a: REC(1, 2), usage: used(171000) }, { a: REC(2), usage: used(100000) }, { a: SET }], { size: 6000 }), o = await go(r);
  ok(r.seen[1].followUp.includes('R(o:1)') && r.seen[1].followUp.includes('(남은 자리가 모자라 싣지 않음: {"q":"about","target":"o:2"}. 더 좁게 물으면 실린다)') && r.seen[2].followUp.includes('R(o:2)') && o.end === 'answer', 'a query that did not fit is named, and asked again it is put in');
  const f = rig([{ a: REC(1), usage: used(179000) }, { a: REC(2), usage: used(179100) }, { a: SET }], { size: 6000 }), of = await go(f);
  ok(of.answer?.decision === 'set' && of.end === 'context' && f.seen[1].followUp.includes('"o:1"') && f.runs.length === 2 && f.seen[2].followUp.includes('싣지 못한 질의: {"q":"about","target":"o:2"}.'), 'nothing fitted: told to ask more narrowly; nothing again: the last call');
  const g = rig([{ a: REC(1), usage: used(179000) }, { a: REC(2), usage: used(100000) }, { a: REC(1), usage: used(179000) }, { a: SET }], { size: 6000 }), og = await go(g);
  ok(og.end === 'answer' && g.runs.length === 3, 'one that fitted in between: the count starts again');
  const u = rig([{ a: REC(1), usage: {} }, { a: REC(2), usage: {} }, { a: SET }], { size: 6000 }), ou = await go(u, { held: { tokens: 170000, chars: 9000 } });
  ok(ou.end === 'context', 'a reply without a usage: the tokens held before and the characters since are counted'); }

console.log('a closed connection stops it; no memory: no search');
{ let gone = false;
  const r = rig([{ a: REC(1) }, { a: SET }]), o = await go({ ...r, chat: async (...a) => { const x = await r.chat(...a); gone = true; return x; } }, { aborted: () => gone });
  ok(o.error === 'aborted' && o.end === 'aborted' && r.seen.length === 1 && r.runs.length === 0, 'closed after the first call: no search, no second call');
  let after = false;
  const q = rig([{ a: REC(1) }, { a: SET }]), oq = await go({ ...q, runQueries: (...a) => { after = true; return q.runQueries(...a); } }, { aborted: () => after });
  ok(oq.error === 'aborted' && oq.rounds[0].sent === false && oq.rounds[0].failRefs[0].id === 77, 'closed after a search: its results count as not delivered');
  const s = rig([{ a: REC(1) }, { a: REC(1) }]), os = await go(s, { noSearch: true, noSearchWhy: '이번에는 기억을 읽을 수 없다' });
  ok(os.error === 'parse' && s.runs.length === 0 && s.seen.length === 2 && os.detail.includes('이번에는 기억을 읽을 수 없다'), `no memory: asked once more to answer, then its own reason (${os.detail})`); }

console.log('odd replies, the reservation store, the usage of a decision');
{ const e = rig([{ a: { ...REC(), recall: [] } }, { a: SET }]), oe = await go(e);
  ok(e.runs.length === 1 && oe.answer?.decision === 'set', 'an empty recall gets the words that say how to ask');
  const bad = await go(rig([{ a: 'no json here' }]));
  ok(bad.answer === null && !bad.error && bad.end === 'error', 'no JSON: answer null (the bridge reports parse)');
  const u = usageSum((await go(rig([{ a: REC(1) }, { a: SET }]))).calls);
  ok(u.input === 2000 && u.output === 20, 'usageSum adds the calls');
  let t = 0; const st = new PrefetchStore(30 * 60000, () => t), five = [1, 2, 3, 4, 5].map((n) => ({ q: 'about', target: `o:${n}` }));
  st.put('w/claude', five);
  const p1 = st.take('w/claude');
  ok(p1.queries.length === 5 && !st.take('w/claude'), 'all of it, used once');
  st.giveBack('w/claude', p1); ok(st.take('w/claude') === p1, 'given back when the request ended before any CLI call');
  st.put('w/claude', five); t += 31 * 60000; ok(st.take('w/claude') === null, 'dropped after 30 min'); }

console.log('reportTurn');
{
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


console.log('summary for the mod');
{ const s = recallSummary([{ log: [{ q: 'about', target: 'o:3050', hits: 3 }, { q: 'game', target: 'say "error": x', hits: 0, err: 'target' }] }], true);
  ok(!/["\\]/.test(s) && !/\berror\b|\banswer\b/i.test(s) && s.startsWith('미리 찾음'), `no quotes/keys (${s})`); }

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

{ // a lookup without pages (records 1..9 of 10,000 characters) gives a page's worth however much room there is, and says where to go on
  const parts = Array.from({ length: 9 }, (_, i) => `e:${i + 1} `.padEnd(10000, '.')), stop = (n) => `(이어 보기는 "e:${n + 1}~9")`;
  const [cut] = fitRoom([{ name: '"e:1~9"', text: parts.join('\n'), parts, stop }]), [small] = fitRoom([{ name: '"e:1~9"', text: parts.join('\n'), parts, stop }], 12000);
  ok(cut.sent && cut.text.length <= PAGE_CHARS && cut.text.endsWith('(이어 보기는 "e:3~9")') && small.sent && small.text.endsWith('(이어 보기는 "e:2~9")'), 'a lookup without pages: at most one page, then the range to go on with', `${cut.text.length}`);
}

console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
