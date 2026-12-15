// eventsfacts.test.mjs — body.events_facts v2 (chat-only, matched by chat id against timeline[kind="chat"] + recent.chat):
// version check (v2), missing/malformed warnings without text fallback, host from_real resolution,
// chat id matching and cutReport sync in select-report.mjs + select-brief.mjs, and plan.mjs onSideWarnings wiring.
// Needs the game graph (KG_DATA).
// Run: node test/eventsfacts.test.mjs
import { readEventsFacts, sliceEventsFacts, EVENTS_FACTS_V } from '../eventsfacts.mjs';
import { assemble } from '../assemble.mjs';
import { createSelector, readSideBundle } from '../select.mjs';
import { cutReport } from '../select-report.mjs';
import { dropRules } from '../select-brief.mjs';
import { createPlan } from '../plan.mjs';
import { hostUtterance } from '../front.mjs';
import { findGame } from '../memory.mjs';
import { briefRawOf } from './assemble-drive.mjs';
import { eventsFacts as EF, goalFacts, gearFacts, vitalsFacts, worldFacts, stockFacts, makePlanBody } from './report-fixture.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => {
  checks++;
  if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); }
  else console.log(`  [OK] ${what}`);
};

const mkRep = (trigger = 'periodic', { timeline = [], recent = {}, state = {} } = {}) => ({
  wake: { trigger },
  timeline,
  state: {
    work: { goal_now: { text: '없음', by: 'none' }, ...(state.work || {}) },
    body: { me: { hp: '100/100', tile: '0,0' }, ...(state.body || {}) },
    world: { ...(state.world || {}) },
  },
  recent,
});

// ---- 1. readEventsFacts v2 valid & invalid payloads
{
  const r = readEventsFacts(EF({
    chat: [
      { id: 1, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '@Claude 안녕' },
      { id: 2, from: '호스트', from_real: false, host: true, is_me: false, to_me: true, text: '@Claude 이름 미확인' },
      { id: 3, from: 'Claude', from_real: true, host: false, is_me: true, to_me: false, text: '안녕!' },
      { id: 4, from: 'ChatGPT', from_real: true, host: false, is_me: false, to_me: false, text: '같이 하자' },
    ],
  }));
  ok(EVENTS_FACTS_V === 2 && r.known && r.warning === ''
    && r.chat.length === 4 && r.chat[0].id === 1 && r.chat[0].from_real === true
    && r.chat[1].from_real === false && r.chat[2].is_me === true && r.chat[3].is_me === false,
    'v2 valid payload parses chat[] with ids cleanly');
}

for (const [what, input, warn] of [
  ['missing', undefined, 'body.events_facts missing'],
  ['null', null, 'body.events_facts missing'],
  ['v0', { v: 0 }, 'body.events_facts v 0 (reads v 2)'],
  ['v1 rejected', { v: 1, events: [], chat: [] }, 'body.events_facts v 1 (reads v 2)'],
  ['v3 rejected', EF({ v: 3 }), 'body.events_facts v 3 (reads v 2)'],
  ['no chat list', { v: 2 }, 'body.events_facts has no chat list'],
  ['invalid chat entry (string)', EF({ chat: ['bad'] }), 'body.events_facts has invalid chat entry'],
  ['invalid chat entry (empty object)', EF({ chat: [{}] }), 'body.events_facts has invalid chat entry'],
  ['invalid chat entry (missing id)', EF({ chat: [{ from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: 'hi' }] }), 'body.events_facts has invalid chat entry'],
  ['invalid chat entry (negative id)', EF({ chat: [{ id: -1, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: 'hi' }] }), 'body.events_facts has invalid chat entry'],
  ['invalid chat entry (duplicate id)', EF({ chat: [{ id: 5, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: 'a' }, { id: 5, from: 'Claude', from_real: true, host: false, is_me: true, to_me: false, text: 'b' }] }), 'body.events_facts has invalid chat entry'],
  ['invalid chat entry (missing to_me)', EF({ chat: [{ id: 1, from: 'Luminous', from_real: true, host: true, is_me: false, text: 'hi' }] }), 'body.events_facts has invalid chat entry'],
  ['invalid chat entry (non-boolean host)', EF({ chat: [{ id: 1, from: 'Luminous', from_real: true, host: 'yes', is_me: false, to_me: true, text: 'hi' }] }), 'body.events_facts has invalid chat entry'],
]) {
  const r = readEventsFacts(input);
  ok(!r.known && r.chat.length === 0 && r.warning === `${warn}: chat values not known`,
    `${what}: known=false with warning "${r.warning}"`);
}

// Report chat id matching across timeline[kind="chat"] + recent.chat
{
  const repBoth = mkRep('periodic', {
    recent: { chat: [{ id: 10, who: 'Luminous', host: true, ago_s: 30, text: '이전 말' }] },
    timeline: [
      { kind: 'event', seq: 1, ago_s: 5, text: '일반 사건' },
      { kind: 'chat', id: 11, who: 'Luminous', host: true, ago_s: 1, text: '새 말' },
    ],
  });
  const efMatch = EF({
    chat: [
      { id: 10, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '이전 말' },
      { id: 11, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '새 말' },
    ],
  });
  const efWrongId = EF({
    chat: [
      { id: 10, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '이전 말' },
      { id: 99, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '새 말' },
    ],
  });
  const rOk = readEventsFacts(efMatch, repBoth);
  const rBad = readEventsFacts(efWrongId, repBoth);
  const rDup = readEventsFacts(efMatch, mkRep('periodic', {
    recent: { chat: [{ id: 10, who: 'Luminous', host: true, text: 'a' }] },
    timeline: [{ kind: 'chat', id: 10, who: 'Luminous', host: true, text: 'a' }],
  }));
  ok(rOk.known && rOk.chat.length === 2 && !rBad.known && rBad.warning.includes('chat id mismatch') && !rDup.known && rDup.warning.includes('invalid or duplicate id'),
    'readEventsFacts(ef, report) matches chat ids across recent.chat + timeline[kind=chat] and rejects mismatch/duplicate');
}

// ---- 2. Host fallback name ("호스트", from_real:false) skipped to find earlier real host name
{
  const { game } = findGame();
  const briefRaw = briefRawOf();
  const sel = createSelector({ game, briefRaw, cfg: {}, logsDir: null });
  const rep = mkRep('periodic', {
    state: { world: { host: { in_world: true, distance: 5 } } },
    recent: { chat: [{ id: 1, who: 'Luminous', host: true, ago_s: 30, text: '@Claude 안녕' }] },
    timeline: [{ kind: 'chat', id: 2, who: '호스트', host: true, ago_s: 5, text: '@Claude 다시' }],
  });
  const ef = EF({
    chat: [
      { id: 1, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '@Claude 안녕' },
      { id: 2, from: '호스트', from_real: false, host: true, is_me: false, to_me: true, text: '@Claude 다시' },
    ],
  });
  const sOk = sel.select({ report: rep, name: 'Claude', eventsFacts: ef });
  const sMiss = sel.select({ report: rep, name: 'Claude' });
  ok(sOk.report.state.world.host.name === 'Luminous' && sOk.log.host_name === true && sOk.log.events_facts_warning === undefined,
    'select() skips host fallback (from_real:false) and picks earlier real host name without string compare');
  ok(!('name' in sMiss.report.state.world.host) && sMiss.log.events_facts_warning?.startsWith('body.events_facts missing'),
    'missing events_facts does not fall back to report chat and logs events_facts_warning');
}

// ---- 3. Chat anchor removal + cutReport chat sync (cut old teammate does not revive b.r.mates; timeline chat kept)
{
  const efSelfHostOnly = EF({
    chat: [
      { id: 1, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '@Claude 와' },
      { id: 2, from: 'Claude', from_real: true, host: false, is_me: true, to_me: false, text: '응!' },
    ],
  });
  const efWithMate = EF({
    chat: [
      ...efSelfHostOnly.chat,
      { id: 3, from: 'ChatGPT', from_real: true, host: false, is_me: false, to_me: false, text: '나도 갈게' },
    ],
  });
  const lyingReport = mkRep('periodic', {
    recent: { chat: [{ id: 1, who: 'ChatGPT', host: false, text: '동료 말' }] },
  });
  ok(dropRules(lyingReport, { eventsFacts: efSelfHostOnly }).has('b.r.mates'),
    'self (is_me:true) and host lines drop b.r.mates regardless of report text');
  ok(!dropRules(mkRep('periodic'), { eventsFacts: efWithMate }).has('b.r.mates'),
    'teammate line (!host && !is_me) keeps b.r.mates');
  ok(dropRules(lyingReport, { eventsFacts: null }).has('b.r.mates'),
    'missing events_facts drops b.r.mates without falling back to report text');

  // Non-slim cutReport: teammate line at recent.chat[0] is pushed out by >2500 chars of newer self chat;
  // timeline chat stays uncut and recent.chat_more records dropped count.
  const longText = '가'.repeat(240);
  const recentChat = [{ id: 100, who: 'ChatGPT', ago_s: 500, text: '아주 옛날 동료 말' }];
  const efChat = [{ id: 100, from: 'ChatGPT', from_real: true, host: false, is_me: false, to_me: false, text: '아주 옛날 동료 말' }];
  for (let i = 0; i < 14; i++) {
    const cid = 101 + i;
    recentChat.push({ id: cid, who: 'Claude', is_me: true, ago_s: 100 - i, text: `${longText} #${i}` });
    efChat.push({ id: cid, from: 'Claude', from_real: true, host: false, is_me: true, to_me: false, text: `${longText} #${i}` });
  }
  const tlChat = { kind: 'chat', id: 200, who: 'Luminous', host: true, ago_s: 1, text: '방금 한 말' };
  efChat.push({ id: 200, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '방금 한 말' });

  const bigReport = mkRep('periodic', { recent: { chat: recentChat }, timeline: [tlChat] });
  const cut = cutReport(bigReport, {});
  const parsedEf = readEventsFacts(EF({ chat: efChat }), bigReport);
  const slicedByReport = sliceEventsFacts(parsedEf, cut.report);
  ok(cut.cuts.some((c) => c.id === 'chat')
    && cut.report.recent.chat_more === recentChat.length - cut.report.recent.chat.length
    && cut.report.recent.chat.every((x) => typeof x === 'object' && Number.isInteger(x.id))
    && cut.report.timeline.length === 1 && cut.report.timeline[0].id === 200
    && slicedByReport.known
    && !slicedByReport.chat.some((c) => c.id === 100)
    && slicedByReport.chat.some((c) => c.id === 200)
    && dropRules(cut.report, { eventsFacts: { v: EVENTS_FACTS_V, chat: slicedByReport.chat } }).has('b.r.mates'),
    'cut sync: sliceEventsFacts slices events_facts.chat by surviving ids in cut.report, preserves timeline chat, sets recent.chat_more, and drops b.r.mates');
}

// ---- 4. plan.mjs onSideWarnings wires events_facts_warning in both selected and non-selected paths
{
  const seen = [];
  const makePlan = (selector) => createPlan({
    MEMBERS: { claude: { cli: 'claude', name: 'Claude' } },
    cfg: { prefetchTtlMin: 30, aiPlayers: '', memoryIndex: false, recall: false, recallBudget: {} },
    call: async () => ({ ok: true, text: JSON.stringify({ decision: 'keep', why: 'ok' }), ms: 1, detail: '' }),
    game: null,
    briefFor: () => 'brief',
    busy: new Set(),
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) },
    log: () => {},
    recallLog: () => {},
    lat: { claude: [] },
    p90Sec: () => 10,
    DEADLINE_SEC: 60,
    selector,
    onSideWarnings: (ws) => seen.push(ws),
  });
  const validBody = makePlanBody({
    member: 'claude',
    world: '',
    report_id: 1,
    goal_rev: 1,
    report: mkRep('periodic'),
    stock: stockFacts(),
    goal_facts: goalFacts(),
    events_facts: EF(),
    gear_facts: gearFacts({ usable_picks: 1 }),
    vitals_facts: vitalsFacts({ last_fight_downs: 0 }),
    world_facts: worldFacts({ food: { hunger: 80 } }),
  });
  const briefRaw = briefRawOf();
  const selPlan = makePlan(createSelector({ game: null, briefRaw, cfg: {}, logsDir: null }));
  const rawPlan = makePlan(null);
  await selPlan({ ...validBody, events_facts: undefined });
  await selPlan(validBody);
  await rawPlan({ ...validBody, events_facts: { v: 0 } });
  await rawPlan(validBody);
  const mismatchRep = mkRep('host_said', {
    recent: { chat: [{ id: 1, who: 'Luminous', host: true, text: '앞 말' }] },
    timeline: [{ kind: 'chat', id: 2, who: 'Luminous', host: true, text: '최신 말' }],
  });
  const shortSideChat = EF({ chat: [{ id: 1, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '앞 말' }] });
  await selPlan({ ...validBody, report: mismatchRep, events_facts: shortSideChat });
  await rawPlan({ ...validBody, report: mismatchRep, events_facts: shortSideChat });
  ok(seen.length === 6
    && seen[0].events_facts.includes('body.events_facts missing')
    && seen[1].events_facts === ''
    && seen[2].events_facts.includes('body.events_facts v 0')
    && seen[3].events_facts === ''
    && seen[4].events_facts.includes('chat id mismatch (1 vs 2)')
    && seen[5].events_facts.includes('chat id mismatch (1 vs 2)'),
    'plan.mjs onSideWarnings reports and clears events_facts_warning (including chat id mismatch) in both selected and non-selected paths',
    JSON.stringify(seen));

  // Chat id mismatch rejects truncated side chat so hostUtterance never picks an older utterance
  const parsedMismatch = readEventsFacts(shortSideChat, mismatchRep);
  const pickedUtt = hostUtterance(mismatchRep, 'claude', undefined, { eventsFacts: shortSideChat });
  ok(!parsedMismatch.known && parsedMismatch.warning.includes('chat id mismatch (1 vs 2)') && pickedUtt === '',
    'chat id mismatch marks events_facts unknown with warning and prevents hostUtterance from picking an older line',
    JSON.stringify({ parsedMismatch, pickedUtt }));

  // assemble propagates goal_facts.shown_fail_refs (v6) rather than legacy events_facts fail_refs
  const rawSide = readSideBundle({
    goal_facts: goalFacts({ shown_fail_refs: [{ id: 119 }] }),
    events_facts: EF(),
  }, mkRep('periodic'));
  const aOk = assemble({
    body: { report_id: 1, goal_rev: 1, report: mkRep('periodic') }, brief: 'B',
  }, { side: rawSide });
  ok(JSON.stringify(aOk.failRefs) === '[{"id":119}]',
    'assemble reads shown_fail_refs from goal_facts v6',
    JSON.stringify(aOk.failRefs));

  // Invalid timeline / recent.chat shapes mark events_facts unknown
  const rBadTl = readEventsFacts(EF(), { wake: { trigger: 'periodic' }, timeline: 'not-an-array' });
  const rBadRecentChat = readEventsFacts(EF(), { wake: { trigger: 'periodic' }, timeline: [], recent: { chat: 'bad' } });
  ok(!rBadTl.known && rBadTl.warning.includes('timeline is not an array')
    && !rBadRecentChat.known && rBadRecentChat.warning.includes('recent.chat is not an array'),
    'malformed report.timeline or report.recent.chat marks events_facts unknown');
}

console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
