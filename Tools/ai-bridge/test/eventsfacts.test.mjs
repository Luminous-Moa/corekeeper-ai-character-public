// eventsfacts.test.mjs — body.events_facts v1 (eventsfacts.mjs readEventsFacts, sidefacts.mjs no-fallback rule):
// version check (v1), missing/malformed warnings without text fallback, R15 host from_real resolution,
// W1 chat cut synchronization in select-report.mjs + select-brief.mjs, and plan.mjs onSideWarnings wiring.
// Needs the game graph (KG_DATA).
// Run: node test/eventsfacts.test.mjs
import { readEventsFacts } from '../eventsfacts.mjs';
import { createSelector } from '../select.mjs';
import { cutReport } from '../select-report.mjs';
import { dropRules } from '../select-brief.mjs';
import { createPlan } from '../plan.mjs';
import { hostUtterance } from '../front.mjs';
import { situationText, situationState } from '../front.mjs';
import { findGame } from '../memory.mjs';
import { briefRawOf } from './assemble-drive.mjs';
import { eventsFacts as EF, goalFacts, gearFacts, vitalsFacts, worldFacts, stockFacts, makePlanBody } from './report-fixture.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => {
  checks++;
  if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); }
  else console.log(`  [OK] ${what}`);
};

// ---- 1. readEventsFacts valid & invalid payloads
{
  const r = readEventsFacts(EF({
    events: [
      { answer_report: 12, ptr_pre: '호스트 지시 #5을 미룸(hold, ', ptr_post: ')' },
      { answer_report: 0, ptr_pre: '', ptr_post: '' },
    ],
    chat: [
      { from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '@Claude 안녕' },
      { from: '호스트', from_real: false, host: true, is_me: false, to_me: true, text: '@Claude 이름 미확인' },
      { from: 'Claude', from_real: true, host: false, is_me: true, to_me: false, text: '안녕!' },
      { from: 'ChatGPT', from_real: true, host: false, is_me: false, to_me: false, text: '같이 하자' },
    ],
  }));
  ok(r.known && r.warning === ''
    && r.events.length === 2 && r.events[0].answer_report === 12 && r.events[0].ptr_pre === '호스트 지시 #5을 미룸(hold, ' && r.events[0].ptr_post === ')'
    && r.events[1].answer_report === 0 && r.events[1].ptr_pre === ''
    && r.chat.length === 4 && r.chat[0].from_real === true && r.chat[1].from_real === false && r.chat[2].is_me === true && r.chat[3].is_me === false,
    'v1 valid payload parses events[] and chat[] cleanly');
}

for (const [what, input, warn] of [
  ['missing', undefined, 'body.events_facts missing'],
  ['null', null, 'body.events_facts missing'],
  ['v0', { v: 0 }, 'body.events_facts v 0 (reads v 1)'],
  ['v2', EF({ v: 2 }), 'body.events_facts v 2 (reads v 1)'],
  ['no events list', { v: 1, chat: [] }, 'body.events_facts has no events list'],
  ['no chat list', { v: 1, events: [] }, 'body.events_facts has no chat list'],
  ['invalid event entry (null)', EF({ events: [null] }), 'body.events_facts has invalid event entry'],
  ['invalid event entry (array)', EF({ events: [[]] }), 'body.events_facts has invalid event entry'],
  ['invalid event entry (empty object)', EF({ events: [{}] }), 'body.events_facts has invalid event entry'],
  ['invalid event entry (missing ptr_post)', EF({ events: [{ answer_report: 0, ptr_pre: '' }] }), 'body.events_facts has invalid event entry'],
  ['invalid event entry (non-int answer_report)', EF({ events: [{ answer_report: '12', ptr_pre: '', ptr_post: '' }] }), 'body.events_facts has invalid event entry'],
  ['invalid chat entry (string)', EF({ chat: ['bad'] }), 'body.events_facts has invalid chat entry'],
  ['invalid chat entry (empty object)', EF({ chat: [{}] }), 'body.events_facts has invalid chat entry'],
  ['invalid chat entry (missing to_me)', EF({ chat: [{ from: 'Luminous', from_real: true, host: true, is_me: false, text: 'hi' }] }), 'body.events_facts has invalid chat entry'],
  ['invalid chat entry (non-boolean host)', EF({ chat: [{ from: 'Luminous', from_real: true, host: 'yes', is_me: false, to_me: true, text: 'hi' }] }), 'body.events_facts has invalid chat entry'],
]) {
  const r = readEventsFacts(input);
  ok(!r.known && r.events.length === 0 && r.chat.length === 0 && r.warning === `${warn}: event and chat values not known`,
    `${what}: known=false with warning "${r.warning}"`);
}

// Pre-cut events length mismatch returns known=false, emits warning, and preserves raw report events untouched
{
  const repMismatch = {
    trigger: 'periodic',
    goal_now: { text: '없음' },
    events: [
      '계획 2단계를 모두 끝냄',
      '호스트 지시 #5을 미룸(hold, 까닭은 last_decision(보고 #10 답))',
    ],
  };
  const efShort = EF({
    events: [{ answer_report: 10, ptr_pre: '호스트 지시 #5을 미룸(hold, ', ptr_post: ')' }],
  });
  const gfLd = goalFacts({ last_decision: { report: 10, head: 'hold', why: '원문 why' } });
  const rMis = readEventsFacts(efShort, repMismatch);
  ok(!rMis.known && rMis.warning.includes('events length mismatch (1 != 2)'),
    `readEventsFacts(ef, report) rejects length mismatch with warning (${rMis.warning})`);
  const tx = situationText(repMismatch, 'Claude', { goalFacts: gfLd, eventsFacts: efShort });
  const st = situationState(repMismatch, { goalFacts: gfLd, eventsFacts: efShort });
  ok(tx.includes('최근 일: 계획 2단계를 모두 끝냄 / 호스트 지시 #5을 미룸(hold, 까닭은 last_decision(보고 #10 답))')
    && st.includes('- 계획 2단계를 모두 끝냄\n- 호스트 지시 #5을 미룸(hold, 까닭은 last_decision(보고 #10 답))'),
    'events length mismatch skips pointer substitution and preserves every raw event line unchanged',
    JSON.stringify({ tx, st }));
}

// ---- 2. R15 counterexample: host fallback name ("호스트", from_real:false) skipped to find earlier real host name
{
  const { game } = findGame();
  const briefRaw = briefRawOf();
  const sel = createSelector({ game, briefRaw, cfg: {}, logsDir: null });
  const rep = {
    trigger: 'periodic',
    host: { dist: 5 },
    chat: [
      { from: 'Luminous', host: true, ago_s: 30, text: '@Claude 안녕' },
      { from: '호스트', host: true, ago_s: 5, text: '@Claude 다시' },
    ],
  };
  const ef = EF({
    chat: [
      { from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '@Claude 안녕' },
      { from: '호스트', from_real: false, host: true, is_me: false, to_me: true, text: '@Claude 다시' },
    ],
  });
  const sOk = sel.select({ report: rep, name: 'Claude', eventsFacts: ef });
  const sMiss = sel.select({ report: rep, name: 'Claude' });
  ok(sOk.report.host.name === 'Luminous' && sOk.log.host_name === true && sOk.log.events_facts_warning === undefined,
    'R15: select() skips host fallback (from_real:false) and picks earlier real host name without string compare');
  ok(!('name' in sMiss.report.host) && sMiss.log.events_facts_warning?.startsWith('body.events_facts missing'),
    'R15: missing events_facts does not fall back to report.chat and logs events_facts_warning');
}

// ---- 3. W1 chat anchor removal + cutReport chat sync (cut old teammate does not revive b.r.mates)
{
  const efSelfHostOnly = EF({
    chat: [
      { from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '@Claude 와' },
      { from: 'Claude', from_real: true, host: false, is_me: true, to_me: false, text: '응!' },
    ],
  });
  const efWithMate = EF({
    chat: [
      ...efSelfHostOnly.chat,
      { from: 'ChatGPT', from_real: true, host: false, is_me: false, to_me: false, text: '나도 갈게' },
    ],
  });
  // Report text has lying mate line, but events_facts has only self & host -> b.r.mates dropped (no text fallback)
  const lyingReport = { trigger: 'periodic', chat: [{ from: 'ChatGPT', host: false, text: '동료 말' }] };
  ok(dropRules(lyingReport, { eventsFacts: efSelfHostOnly }).has('b.r.mates'),
    'W1: self (is_me:true) and host lines drop b.r.mates regardless of report.chat text or missing "(나)" suffix');
  ok(!dropRules({ trigger: 'periodic', chat: [] }, { eventsFacts: efWithMate }).has('b.r.mates'),
    'W1: teammate line (!host && !is_me) keeps b.r.mates');
  ok(dropRules(lyingReport, { eventsFacts: null }).has('b.r.mates'),
    'W1: missing events_facts drops b.r.mates without falling back to report.chat');

  // Non-slim cutReport: teammate line at index 0 is pushed out by >2500 chars of newer self/host chat
  const longText = '가'.repeat(240);
  const rawChat = [{ from: 'ChatGPT', ago_s: 500, text: '아주 옛날 동료 말' }];
  const efChat = [{ from: 'ChatGPT', from_real: true, host: false, is_me: false, to_me: false, text: '아주 옛날 동료 말' }];
  for (let i = 0; i < 14; i++) {
    rawChat.push({ from: 'Claude(나)', ago_s: 100 - i, text: `${longText} #${i}` });
    efChat.push({ from: 'Claude', from_real: true, host: false, is_me: true, to_me: false, text: `${longText} #${i}` });
  }
  const bigReport = { trigger: 'periodic', chat: rawChat };
  const cut = cutReport(bigReport, { eventsFacts: EF({ chat: efChat }) });
  ok(cut.cuts.some((c) => c.id === 'chat')
    && cut.eventsFacts.chat.length < efChat.length
    && !cut.eventsFacts.chat.some((c) => c.from === 'ChatGPT')
    && dropRules(cut.report, { eventsFacts: cut.eventsFacts }).has('b.r.mates'),
    'W1 cut sync: cutReport slices events_facts.chat identically so dropped old teammate does not revive b.r.mates');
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
    report: { trigger: 'periodic' },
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
  await selPlan({ ...validBody, report: { trigger: 'periodic', events: ['사건 A', '사건 B'] }, events_facts: EF({ events: [{ answer_report: 0, ptr_pre: '', ptr_post: '' }] }) });
  await rawPlan({ ...validBody, report: { trigger: 'periodic', events: ['사건 A', '사건 B'] }, events_facts: EF({ events: [{ answer_report: 0, ptr_pre: '', ptr_post: '' }] }) });
  await selPlan({ ...validBody, report: { trigger: 'host_said', chat: [{ from: 'Luminous', host: true, text: '앞 말' }, { from: 'Luminous', host: true, text: '최신 말' }] }, events_facts: EF({ chat: [{ from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '앞 말' }] }) });
  await rawPlan({ ...validBody, report: { trigger: 'host_said', chat: [{ from: 'Luminous', host: true, text: '앞 말' }, { from: 'Luminous', host: true, text: '최신 말' }] }, events_facts: EF({ chat: [{ from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '앞 말' }] }) });
  ok(seen.length === 8
    && seen[0].events_facts.includes('body.events_facts missing')
    && seen[1].events_facts === ''
    && seen[2].events_facts.includes('body.events_facts v 0')
    && seen[3].events_facts === ''
    && seen[4].events_facts.includes('events length mismatch (1 != 2)')
    && seen[5].events_facts.includes('events length mismatch (1 != 2)')
    && seen[6].events_facts.includes('chat length mismatch (1 != 2)')
    && seen[7].events_facts.includes('chat length mismatch (1 != 2)'),
    'plan.mjs onSideWarnings reports and clears events_facts_warning (including events & chat length mismatch) in both selected and non-selected paths',
    JSON.stringify(seen));

  // Chat length mismatch rejects truncated side chat so hostUtterance never picks an older utterance
  const chatMismatchRep = {
    trigger: 'host_said',
    chat: [
      { from: 'Luminous', host: true, ago_s: 30, text: '@Claude 옛날 말' },
      { from: 'Luminous', host: true, ago_s: 1, text: '@Claude 방금 한 말' },
    ],
  };
  const shortSideChat = EF({
    chat: [{ from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '@Claude 옛날 말' }],
  });
  const parsedMismatch = readEventsFacts(shortSideChat, chatMismatchRep);
  const pickedUtt = hostUtterance(chatMismatchRep, 'claude', undefined, { eventsFacts: shortSideChat });
  ok(!parsedMismatch.known && parsedMismatch.warning.includes('chat length mismatch (1 != 2)') && pickedUtt === '',
    'chat length mismatch marks events_facts unknown with warning and prevents hostUtterance from picking an older line',
    JSON.stringify({ parsedMismatch, pickedUtt }));
}

console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
