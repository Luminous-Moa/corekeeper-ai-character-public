// front.test.mjs — the memory front (front.mjs) without network or CLI: the gate's verdict and batches, the host's words and
// who they name, the reading (it goes on until it answers, and ends at a repeat, the time, a full conversation or a closed
// connection), the block for the member's turn and what stands there when the reading broke off, and plan.mjs with it.
// Run: node test/front.test.mjs   (KG_DATA for the game graph; a small temp world)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import * as F from '../front.mjs';
import { findGame, linksFollow } from '../memgraph.mjs';
linksFollow(true);
import { goalFrom, eventsFrom, makePlanBody } from './report-fixture.mjs';
const side = (r, member = null) => ({ goalFacts: goalFrom(r), eventsFacts: eventsFrom(r, {}, { member }) });

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${String(extra).slice(0, 400)}` : ''}`); } else console.log(`  [OK] ${what}`); };

// ---------------------------------------------------------------- verdict
const v = (p, g, u = '안녕', okk = true) => F.verdict({ ok: okk, pPast: p, pGame: g }, u);
ok(v(0.5, 0).need && v(0.5, 0).why === 'past', 'past >= 0.5 → need');
ok(!v(0.49, 0.44).need, 'past 0.49, game 0.44 → no');
ok(v(0, 0.45).need && v(0, 0.45).why === 'game', 'game >= 0.45 → need');
ok(v(0.69, 0.49).need && !F.verdict({ ok: true, pPast: 0.69, pGame: 0.49 }, '안녕', { p: 0.7, g: 0.5 }).need, 'thresholds given (0.7/0.5): 0.69/0.49 → no');
ok(v(0.1, 0.1, '곡괭이 또 부서졌어? 다시 만들어').need && v(0.1, 0.1, '곡괭이 또 부서졌어? 다시 만들어').why === 'words', '또·다시 in the words → need');
ok(v(0, 0, '안녕', false).need && v(0, 0, '안녕', false).why === 'gate-error', 'gate error → need');

const tlChat = (xs) => xs.map((c, i) => ({
  kind: 'chat',
  id: c.id ?? (i + 1),
  ago_s: c.ago_s ?? 0,
  who: c.who ?? c.from ?? (c.host ? 'Luminous' : 'Gemini'),
  ...(c.to ? { to: c.to } : {}),
  ...(c.host ? { host: true } : {}),
  ...(c.is_me ? { is_me: true } : {}),
  ...(c.to_me !== undefined ? { to_me: c.to_me } : {}),
  text: c.text ?? '',
}));
const hostRep = (chatList, extra = {}) => ({
  wake: { trigger: 'host_said' },
  timeline: tlChat(chatList),
  ...(extra.order ? { state: { work: { host_orders: [{ ...extra.order, active: true }] } } } : {}),
  ...(extra.lastDecision ? { timeline: [...tlChat(chatList), { kind: 'my_decision', report: 1, ago_s: 10, what: extra.lastDecision.what, ...(extra.lastDecision.why ? { why: extra.lastDecision.why } : {}) }] } : {}),
});

// ---------------------------------------------------------------- host words, chat lines
const rep = {
  wake: { trigger: 'host_said' },
  timeline: tlChat([
    { who: 'Gemini(나)', is_me: true, ago_s: 30, text: '구리 다 캤어!' },
    { who: 'Luminous', to: 'Gemini', host: true, ago_s: 20, text: '@Gemini 고마워' },
    { who: 'Gemini(나)', is_me: true, ago_s: 10, text: '응!' },
    { who: 'Luminous', to: 'Gemini', host: true, to_me: true, ago_s: 0, text: '@Gemini 아까 그거 하나 더 만들어 줘' },
  ]),
};
ok(F.hostUtterance(rep, null, undefined, side(rep)) === '@Gemini 아까 그거 하나 더 만들어 줘', 'host_said: the newest host line');
ok(F.hostUtterance({ ...rep, wake: { trigger: 'goal_end' } }, null, undefined, side({ ...rep, wake: { trigger: 'goal_end' } })) === '', 'not host_said: no utterance');
const cl = F.chatLines(eventsFrom(rep), F.hostUtterance(rep, null, undefined, side(rep)));

// ---------------------------------------------------------------- the gate's answer
ok(F.gateValues({ answers: [{ name: 'kind', probabilities: [{ value: 'past', probability: 0.8 }, { value: 'now', probability: 0.2 }] }, { name: 'game', probability: 0.1 }] })?.pPast === 0.8, 'gateValues: numbers read');
ok(F.gateValues({ answers: [] }) === null && F.gateValues({ answers: [{ name: 'kind', probabilities: [{ value: 'past', probability: '0.8' }] }, { name: 'game', probability: 0.1 }] }) === null
  && F.gateValues({ answers: [{ name: 'kind', probabilities: [{ value: 'past', probability: 0.9 }] }] }) === null, 'gateValues: empty answers, a string probability, no game → null (an error: need)');
// ---------------------------------------------------------------- a small world for run() and plan.mjs
const { game } = findGame(process.env.KG_DATA || undefined);
ok(!!game, 'game graph found (KG_DATA)');
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'front-test-'));
const W = 'c'.repeat(32), dir = path.join(T, 'AIPlayers', W, 'gemini');
fs.mkdirSync(dir, { recursive: true });
const ev = (id, kind, play, ents, d, run = null, src = 'game') => JSON.stringify({ id, sess: 's', t: 1, play, world: W, char: 'gemini', kind, run, ents, src, d });
fs.writeFileSync(path.join(dir, 'events.jsonl'), [
  ev(1, 'chat', 50, ['p:Luminous'], { role: 'host', from: 'Luminous', text: '@Gemini 구리 곡괭이 만들어 줘' }, null, 'host'),
  ev(2, 'down', 100, ['enemy:Caveling', 'cell:-5,7', 'area:Slime'], { cause: 'x', enemies: ['Caveling'], c: { hp: 100, tlv: 1, wlv: 1, alv: 0 } }),
].join('\n') + '\n');
fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 600 }));
fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: [3050, 1500], heldId: [] }));
const { MemIndex, context } = await import('../memgraph.mjs');
const ctx = context({ root: path.join(T, 'AIPlayers'), world: W, member: 'gemini', game, index: new MemIndex(dir, game), tile: null });

const LOGS = path.join(T, 'logs'); fs.mkdirSync(LOGS);
const lastLog = () => JSON.parse(fs.readFileSync(path.join(LOGS, 'front.jsonl'), 'utf8').trim().split('\n').pop());
const G = (p, g) => ({ ok: true, pPast: p, pGame: g, ms: 1, ps: { past: p } });
const R = hostRep([{ who: 'Luminous', host: true, to_me: true, text: '@Gemini 전에 쓰러진 데 어디야?' }]);
// a front that gives these replies in order (the last one again after them); seen: what each call got, one row a call
function talk(...replies) {
  const seen = [];
  let conversations = 0;
  const open = (member, world, system) => {
    const conv = ++conversations;
    let n = 0;
    return { say: async (turn, o) => {
      seen.push({ member, conv, system, turn, ...o });
      let a = replies[Math.min(n++, replies.length - 1)];
      if (typeof a === 'function') a = await a();
      return a?.ok === false ? { ms: 5, text: '', ...a } : { ok: true, ms: 5, text: typeof a.text === 'string' ? a.text : JSON.stringify(a.text || a), usage: a.usage || { input: 1000, cached: 900, cache_write: 0, output: 10 } };
    } };
  };
  return { open, seen };
}
const ASK = (...recall) => ({ decision: 'recall', recall, why: 'w' });
const ANS = (o = {}) => ({ decision: 'answer', found: '', lines: [], ...o });
const mk = (open, { gate = G(0.95, 0), env = {}, ...o } = {}) => F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_GATE_N: '1', ...env }, gate: async () => gate, open, ...o });
// one decision of the front with its block placed
async function runOf(f, { report = R, room, member = 'gemini', c = ctx, ...o } = {}) {
  const x = await f.run({ member, name: member, world: W, reportId: 7, ctx: c, report, ...side(report, member), ...o });
  return { log: x.log, ...x.place(room) };
}
// ---------------------------------------------------------------- N gate calls, averaged, shared
const none = talk(ANS());
{
  const gm = F.gateMean([{ ok: true, pPast: 0.4, pGame: 0.2, ps: { past: 0.4, now: 0.6 } }, { ok: true, pPast: 0.6, pGame: 0.4, ps: { past: 0.6, now: 0.4 } }, { ok: false, err: 'timeout' }], 3);
  ok(gm.ok && gm.got === 2 && gm.n === 3 && Math.abs(gm.pPast - 0.5) < 1e-9 && Math.abs(gm.sdPast - 0.1) < 1e-9 && gm.ps.now === 0.5 && gm.err === 'timeout', 'gateMean: the mean and spread of the answers back, the failed one counted out', JSON.stringify(gm));
  const failed = F.gateMean([{ ok: false, err: 'HTTP 429' }, null], 2);
  ok(!failed.ok && failed.got === 0 && failed.err === 'HTTP 429', 'gateMean: none back → not ok (the verdict: need)');
  // the input names the member by its id; neutral has no name; chat lines go before
  const rq = F.gateRequest({ member: 'gemini', host: 'Luminous', utt: '안녕' });
  ok(rq.input === F.gateInput('gemini', 'Luminous', '안녕') && JSON.stringify(rq.questions) === JSON.stringify(F.gateQuestions('gemini')), 'gate request: the member id by default');
  const rn = F.gateRequest({ member: 'gemini', host: 'Luminous', utt: '안녕', neutral: true, chat: ['Gemini: 응'] });
  ok(!rn.input.includes('gemini') && rn.input.includes('AI 캐릭터에게') && rn.input.startsWith('[바로 앞 대화]') && rn.input.endsWith('"안녕"') && rn.questions[0].instructions.startsWith('AI 캐릭터가'), 'gate request: neutral without the name, chat lines first', rn.input);
}
{
  let calls = 0; const inputs = new Set(); const vals = [0.1, 0.2, 0.3, 0.4];
  const gate = async (req) => { const p = vals[calls++ % 4]; inputs.add(req.input); return { ok: true, pPast: p, pGame: 0.1, ps: { past: p } }; };
  const f = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate, open: none.open });
  const r = await runOf(f, { report: hostRep([{ host: true, to_me: true, text: '@Gemini 고마워' }]) });
  ok(calls === F.GATE.N && r.log.gate_n === F.GATE.N && r.log.gate_got === F.GATE.N && Math.abs(r.log.past - 0.23) < 1e-9 && r.log.past_sd > 0.1 && r.log.need === false, `gate: ${F.GATE.N} calls, the mean (0.23 < 0.5 → no) and spread logged`, JSON.stringify(r.log));
  ok([...inputs][0].includes('AI 캐릭터 gemini에게'), 'gate: the member id in the input by default');
  const logged = lastLog();
  ok(logged.gate_n === F.GATE.N && logged.gate_got === F.GATE.N && typeof logged.past_sd === 'number' && typeof logged.game_sd === 'number', 'front.jsonl: n, got, mean, sd');
  calls = 0;
  const f3 = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_GATE_N: '3', MEM_FRONT_PAST_T: '0.15' }, gate, open: none.open });
  const r3 = await runOf(f3, { report: hostRep([{ host: true, to_me: true, text: '@Gemini 고마워' }]) });
  ok(calls === 3 && r3.log.gate_n === 3 && Math.abs(r3.log.past - 0.2) < 1e-9 && r3.log.need === true && r3.log.why === 'past', 'MEM_FRONT_GATE_N=3 and MEM_FRONT_PAST_T=0.15: 3 calls, mean 0.2 → need', JSON.stringify(r3.log));
  ok(F.createFront({ logsDir: LOGS, env: {}, cfg: { memFrontGateN: 5, memFrontGameT: 0.4, memFrontGateWho: 'neutral' }, readKey: false }).status().gate_n === 5
    && F.createFront({ logsDir: LOGS, env: {}, cfg: { memFrontGameT: 0.4 }, readKey: false }).status().game_t === 0.4
    && F.createFront({ logsDir: LOGS, env: { MEM_FRONT_GATE_N: '999' }, readKey: false }).status().gate_n === F.GATE.N
    && F.createFront({ logsDir: LOGS, env: {}, readKey: false }).status().past_t === 0.5 && F.createFront({ logsDir: LOGS, env: {}, readKey: false }).status().game_t === 0.45, 'settings: config memFrontGateN / memFrontGameT, out of range → default, default thresholds 0.5/0.45');
}
{
  // some calls fail or never answer: the mean of the rest; none: gate error → need
  let i = 0;
  const half = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => (i++ % 2 ? { ok: false, err: 'HTTP 500' } : { ok: true, pPast: 0.8, pGame: 0, ps: { past: 0.8 } }), open: none.open });
  const rh = await runOf(half);
  ok(rh.log.gate_got === F.GATE.N / 2 && rh.log.past === 0.8 && rh.log.need && rh.log.gate_err === 'HTTP 500', 'half the calls fail: the mean of the others, the error noted', JSON.stringify(rh.log));
  let j = 0;
  const t0 = Date.now();
  const slow = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_GATE_N: '4' }, gate: () => (j++ < 2 ? Promise.resolve({ ok: true, pPast: 0.1, pGame: 0.1, ps: {} }) : new Promise(() => {})), open: none.open });
  const rs = await runOf(slow, { report: hostRep([{ host: true, to_me: true, text: '@Gemini 고마워' }]) });
  ok(rs.log.gate_got === 2 && rs.log.need === false && Date.now() - t0 < F.GATE.TIMEOUT_MS + 1500, 'two calls never answer: the batch ends at the time limit with the two back', `${JSON.stringify(rs.log)} ${Date.now() - t0}ms`);
  const dead = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => { throw new Error('net down'); }, open: none.open });
  const rd = await runOf(dead);
  ok(rd.log.gate_got === 0 && rd.log.need && rd.log.why === 'gate-error' && /net down/.test(rd.log.gate_err), 'every call throws: gate error → need');
}
{
  // neutral: the members of one host line share one batch; by id each member has its own
  let calls = 0; const gate = async () => { calls++; await new Promise((r) => setTimeout(r, 30)); return { ok: true, pPast: 0.1, pGame: 0.1, ps: {} }; };
  const all = hostRep([{ host: true, to_me: true, text: '@모두 활 모았다' }]);
  const nf = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_GATE_WHO: 'neutral' }, gate, open: none.open });
  const [a, b] = await Promise.all(['gemini', 'claude'].map((m, k) => nf.run({ member: m, name: m, world: W, reportId: 20 + k, ctx, report: all, ...side(all) })));
  ok(calls === F.GATE.N && !a.log.gate_shared && b.log.gate_shared === true && a.log.gate_who === 'neutral', `neutral: two members, one batch of ${F.GATE.N} (the second shared)`, `calls ${calls}`);
  calls = 0;
  const idf = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate, open: none.open });
  await Promise.all(['gemini', 'claude'].map((m, k) => idf.run({ member: m, name: m, world: W, reportId: 30 + k, ctx, report: all, ...side(all) })));
  ok(calls === 2 * F.GATE.N, 'by id: a batch per member');
  // memFrontGateChat: the chat lines before go into the gate input
  let seenIn = '';
  const cf = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_GATE_CHAT: '2' }, gate: async (req) => { seenIn = req.input; return { ok: true, pPast: 0, pGame: 0, ps: {} }; } });
  const r = await runOf(cf, { report: hostRep([{ who: 'a', text: '하나' }, { who: 'b', text: '둘' }, { who: 'c', text: '셋' }, { host: true, to_me: true, text: '@Gemini 그거 해 줘' }]) });
  ok(seenIn.startsWith('[바로 앞 대화]') && seenIn.includes('b: 둘') && seenIn.includes('c: 셋') && !seenIn.includes('a: 하나') && r.log.gate_chat === 2, 'MEM_FRONT_GATE_CHAT=2: the last two lines before the host line in the gate input', seenIn);
}

// ---------------------------------------------------------------- a line for other members
{
  const M = (t) => JSON.stringify(F.mentions(t));
  ok(M('@Claude 수리하면 되잖아') === '{"ids":["claude"],"all":false}' && F.mentions('@모두 활 들어').all && F.mentions('@all 가자').all && F.mentions('@클로드야 와').ids[0] === 'claude'
    && F.mentions('@allright').ids.length === 0 && !F.mentions('@allright').all && F.mentions('a@claude').ids.length === 0 && F.mentions('@Claudex').ids.length === 0
    && M('@Gemini @그록 둘 다') === '{"ids":["gemini","grok"],"all":false}' && F.mentions('@ChatGPT 좋아').ids[0] === 'gpt', 'mentions: AIMention rules (alias, @모두/@all, Korean particle, word end, e-mail)');
  ok(JSON.stringify(F.namesOthers('@Claude 수리하면 되잖아', 'grok')) === '["claude"]' && F.namesOthers('@Claude 와', 'claude') === null && F.namesOthers('@모두 와', 'grok') === null && F.namesOthers('그냥 말', 'grok') === null && F.namesOthers('@Claude @Grok 와', 'grok') === null, 'namesOthers: only when other members are named and this one is not');
  let gates = 0;
  const f = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => { gates++; return G(0.9, 0.9); }, open: () => { throw new Error('must not be opened'); } });
  const rToClaude = hostRep([{ host: true, text: '@Claude 수리하면 되잖아 왜 새로 만들어?' }]);
  const r = await runOf(f, { member: 'grok', report: rToClaude });
  ok(gates === 0 && r.block === '' && r.log.skipped === 'names-other' && JSON.stringify(r.log.to) === '["claude"]', 'a line to Claude reaching grok: no gate, no call, skipped');
  const logged = lastLog();
  ok(logged.skipped === 'names-other' && logged.member === 'grok', 'front.jsonl: the skip and its reason');
  const custom = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, members: { gemini: { name: 'Gem' }, grok: { name: 'Grok' } }, gate: async () => G(0.1, 0.1) });
  const rToGem = hostRep([{ host: true, text: '@Gem 와' }]);
  const rc = await custom.run({ member: 'grok', name: 'Grok', world: W, reportId: 28, ctx, report: rToGem, ...side(rToGem) });
  ok(rc.log.skipped === 'names-other', 'members from the bridge: its names count');
}

// ---------------------------------------------------------------- the words this member got
{
  // grok #27/#28 of the 11-12 play (Player.log copy, "report #27 sent"): host_order is its own line, the chat ends with
  // four lines to Claude
  const line = (to, text, extra = {}) => ({ who: 'Luminous', to, host: true, text, ...extra });
  const chat = [
    line('모두', '@all 누가 나한테 버섯 수프를 줬는데?'),
    { who: 'Grok(나)', is_me: true, text: '@Luminous 난 안 줬어' },
    line('Claude', '@Claude 빨강 슬라임이 진짜로 그냥 돌아다니는 슬라임 말하는 거야? 보스도 아니고 걔한테 죽으면 어떡해'),
    line('모두', '@모두 나 거대 버섯을 주워왔어. 이거 본 사람 없어?'),
    line('Claude', '@Claude 나 아직 장비가 아무것도 없어!'),
    line('Claude', '@Claude 얌마 이거 투구는 쓰던거잖아 깨지기 직전인데?'),
    line('Claude', '@Claude 그럼 보스한테 가볼까?'),
    line('Claude', '@Claude 수리하면 되잖아 왜 새로 만들어?'),
  ];
  const BIG = '@모두 나 거대 버섯을 주워왔어. 이거 본 사람 없어?';
  const rep27 = hostRep(chat, { order: { id: 4, text: BIG, ago_s: 343, state: '받음' } });
  const rep28 = hostRep(chat, { order: { id: 4, text: BIG, ago_s: 430, state: '받음' } });
  ok(F.hostUtterance(rep27, 'grok', undefined, side(rep27)) === BIG && F.hostUtterance(rep27, null, undefined, side(rep27)) === BIG, 'grok #27: host_order.text, not the newest line to Claude');
  const noOrder = hostRep(chat);
  ok(F.hostUtterance(noOrder, 'grok', undefined, side(noOrder, 'grok')) === BIG && F.hostUtterance(noOrder, 'claude', undefined, side(noOrder, 'claude')) === '@Claude 수리하면 되잖아 왜 새로 만들어?' && F.hostUtterance(noOrder, null, undefined, side(noOrder)) === '@Claude 수리하면 되잖아 왜 새로 만들어?', 'no host_order: the newest line naming this member or @모두 (without member: the newest, as before)');
  const aiGoalRep = hostRep(chat, { order: { id: 4, text: '/ai goal 구리 캐기', state: '따름' } });
  ok(F.hostUtterance(aiGoalRep, 'grok', undefined, side(aiGoalRep, 'grok')) === BIG, 'an /ai goal order is passed over (the chat line to it is used)');
  const cl = F.chatLines(eventsFrom(rep27), BIG);
  ok(cl.length === 3 && cl[2].startsWith('Luminous: @Claude 빨강') && !cl.some((l) => l.includes('수리하면')), 'chat lines: the lines before the chosen words (the later lines to Claude left out)', JSON.stringify(cl));
  const t = talk(ASK({ q: 'find', text: '거대 버섯' }), ANS({ found: '없음', lines: ['1.1'] })), f = mk(t.open);
  const r27 = await runOf(f, { member: 'grok', report: rep27 });
  ok(!r27.log.skipped && r27.log.utt === BIG && r27.log.need && r27.block && t.seen[0].turn.endsWith(BIG), 'grok #27: not skipped, judged and read on its own words', JSON.stringify(r27.log));
  const onlyOther = hostRep(chat.filter((x) => !x.host || x.to === 'Claude')), before = t.seen.length;
  const rs = await runOf(f, { member: 'grok', report: onlyOther });
  ok(rs.log.skipped === 'names-other' && t.seen.length === before, 'no host_order and no line to grok or @모두: skipped');
}
{
  // the game's to_me mark wins over the mention rule
  const toMe = hostRep([{ host: true, text: '@모두 A 해 줘', to_me: true }, { host: true, text: '@모두 B 해 줘', to_me: false }]);
  ok(F.hostUtterance(toMe, 'grok', undefined, side(toMe)) === '@모두 A 해 줘', 'no host_order → the newest line the game marked to_me');
  const noToMe = hostRep([{ host: true, text: '@Grok 와' }, { host: true, text: '@Claude 가' }]);
  ok(F.hostUtterance(noToMe, 'grok', undefined, side(noToMe, 'grok')) === '@Grok 와', 'host line with to_me computed from mention grammar picks @Grok');
}
{
  // two different host lines of one member within SHARE_MS → two batches (the words are in the batch key)
  let calls = 0; const gate = async () => { calls++; return { ok: true, pPast: 0.1, pGame: 0.1, ps: {} }; };
  const f = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate });
  const a = await runOf(f, { report: hostRep([{ host: true, to_me: true, text: '@Gemini 고마워' }]) });
  const b = await runOf(f, { report: hostRep([{ host: true, to_me: true, text: '@Gemini 수고했어' }]) });
  ok(calls === 2 * F.GATE.N && !a.log.gate_shared && !b.log.gate_shared, 'other words of the same member in the window → their own batch');
  // after SHARE_MS the batch is not shared any more (neutral, two members of one line)
  let clock = 5_000_000; calls = 0;
  const nf = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_GATE_WHO: 'neutral' }, gate, now: () => clock });
  const all = hostRep([{ host: true, to_me: true, text: '@모두 쉬자' }]);
  await nf.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 80, ctx, report: all, ...side(all) });
  clock += F.GATE.SHARE_MS - 1;
  const inWin = await nf.run({ member: 'claude', name: 'Claude', world: W, reportId: 81, ctx, report: all, ...side(all) });
  clock += 2;
  const late = await nf.run({ member: 'grok', name: 'Grok', world: W, reportId: 82, ctx, report: all, ...side(all) });
  ok(inWin.log.gate_shared === true && !late.log.gate_shared && calls === 2 * F.GATE.N, `shared within ${F.GATE.SHARE_MS / 1000} s, a new batch after it`);
  // '@모두 @Claude …' reaches grok too (not skipped)
  let g2 = 0;
  const f2 = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => { g2++; return { ok: true, pPast: 0.1, pGame: 0.1, ps: {} }; } });
  const rAllC = hostRep([{ host: true, text: '@모두 @Claude 보스 가자' }]);
  const r = await f2.run({ member: 'grok', name: 'Grok', world: W, reportId: 83, ctx, report: rAllC, ...side(rAllC) });
  ok(!r.log.skipped && g2 === F.GATE.N && F.namesOthers('@모두 @Claude 보스 가자', 'grok') === null, '"@모두 @Claude …" is for grok too: judged, not skipped');
}


// ---------------------------------------------------------------- the reading: one conversation until it answers
const ev1 = { q: 'follow', id: 'e:1' }, ev2 = { q: 'follow', id: 'e:2' }, down = { q: 'when', ago_min: [60, 0], kind: 'down' }, bow = { q: 'game', op: 'how', target: '구리 곡괭이' };
{
  const no = talk(ANS()), rn = await runOf(mk(no.open, { gate: G(0.1, 0.1) }), { report: hostRep([{ host: true, to_me: true, text: '@Gemini 안녕' }]) });
  ok(rn.block === '' && rn.log.need === false && rn.log.end === undefined && !no.seen.length, 'the gate says no: no call, no block');
  const t = talk(ASK(down, bow, { q: 'about', target: 'p:Luminous' }, { q: 'goal', key: 'g:gather:Wood' }), ASK(ev2), ASK(ev1), ASK({ q: 'find', text: '곡괭이' }), ANS({ read: '쓰러진 곳', found: '동굴인에게 쓰러짐', lines: ['5.1'] }));
  const r = await runOf(mk(t.open), { report: hostRep([...Array.from({ length: 9 }, (_, i) => ({ who: 'Gemini(나)', is_me: true, text: `말 ${i}` })), { who: 'Luminous', host: true, to_me: true, text: '@Gemini 전에 쓰러진 데 어디야?' }]) });
  ok(r.log.end === 'answer' && t.seen.length === 5 && r.log.rounds.length === 5 && r.log.rounds[0].queries.length === 4, 'four rounds, four queries at once: as many as it asks', JSON.stringify(r.log));
  ok(new Set(t.seen.map((x) => x.conv)).size === 1 && t.seen.every((x) => x.system === F.FRONT_SYSTEM) && !t.seen[1].turn.includes('캐릭터: gemini') && F.FRONT_SYSTEM.includes('답은 언제나 JSON 하나다.'), 'one conversation: a later turn holds the new results only');
  const first = t.seen[0].turn;
  ok(first.startsWith('캐릭터: gemini\n지금 시각: ') && /\no:1500 /.test(first) && first.includes('말 0') && first.includes('말 8') && first.endsWith('Luminous(호스트): @Gemini 전에 쓰러진 데 어디야?') && !F.FRONT_SYSTEM.includes('emini'), 'the first turn: who, when, the names it has seen, the whole talk before, the words last; the system is the same for all', first);
  ok(t.seen[1].turn.includes('\n4) {"q":"goal"') && t.seen[2].turn.includes('\n5) {"q":"follow","id":"e:2"}\n5.1 [e:2] '), 'the queries are numbered on through the conversation, their lines too', t.seen[2].turn);
  ok(r.block.includes('\n{"q":"follow","id":"e:2"}\n[e:2] ') && r.log.lines_n === 1, 'the picked line stands in the block as it is on record', r.block);
  ok(lastLog().end === 'answer' && lastLog().rounds[1].cached === 900 && lastLog().block_chars === r.block.length, 'front.jsonl: the end, a row per call, the block size');
}
{
  const t = talk(ASK(ev2), ASK(ev2), ASK(ev2), ANS({ found: 'x', lines: ['1.1'] })), r = await runOf(mk(t.open));
  ok(r.log.end === 'repeat' && t.seen.length === 4 && r.log.rounds.filter((x) => x.queries.length).length === 1 && t.seen[3].turn.includes('answer를 적을 차례') && r.block.includes('[e:2]'), 'the same query twice again: told to answer, run once', JSON.stringify(r.log));
  for (const bad of [[], null, { q: 'follow' }]) {
    const e = talk(ASK(ev2), { decision: 'recall', recall: bad }, { decision: 'recall', recall: bad }, { decision: 'recall', recall: bad }, ANS({ found: 'x', lines: ['1.1'] })), re = await runOf(mk(e.open));
    ok(re.log.end === 'repeat' && e.seen.length === 5 && e.seen[2].turn.includes('질의 객체의 배열') && re.block.includes('\n[e:2] '), `recall ${JSON.stringify(bad)} again and again: told how to ask, then to answer; what was found before stays`, JSON.stringify(re.log));
  }
  const ctl = new AbortController();
  const a = talk(ASK(ev2), () => { ctl.abort(); return ASK(ev1); }), ra = await runOf(mk(a.open), { signal: ctl.signal });
  ok(ra.log.end === 'aborted' && ra.block === '' && a.seen.length === 2 && a.seen[0].signal === ctl.signal, 'the connection closed: it stops, nothing for the member');
  const full = { input: 179990, output: 0 };
  const c = talk({ text: ASK(ev2), usage: full }, { text: ASK(ev1), usage: full }, ANS({ found: '자리 없음' })), rc = await runOf(mk(c.open));
  ok(rc.log.end === 'context' && c.seen[1].turn.includes('더 좁게') && c.seen[2].turn.includes('싣지 못한 질의: {"q":"follow","id":"e:1"}') && rc.block.includes('풀이(앞단의 해석): 자리 없음') && rc.block.includes('맞는 줄은 찾지 못했다.'), 'nothing fits twice: told to ask more narrowly, then to answer', JSON.stringify(rc.log));
  const again = talk({ text: ASK(ev2), usage: full }, ASK(ev2), ANS({ found: 'z', lines: ['2.1'] })), rg = await runOf(mk(again.open));
  ok(rg.log.end === 'answer' && rg.log.lines_n === 1 && rg.log.rounds[0].queries[0].sent === false, 'a query left out for room may be asked again', JSON.stringify(rg.log));
}
{
  // four members at once: none waits for another
  let live = 0, peak = 0;
  const wait = async () => { live++; peak = Math.max(peak, live); await new Promise((r) => setTimeout(r, 60)); live--; return ANS({ found: 'x' }); };
  const all = hostRep([{ host: true, to_me: true, text: '@모두 전에 어디서 쓰러졌어?' }]), t = talk(wait), f = mk(t.open);
  const rs = await Promise.all(['claude', 'gpt', 'gemini', 'grok'].map((member) => runOf(f, { member, report: all })));
  ok(peak === 4 && rs.every((r) => r.block) && new Set(t.seen.map((x) => x.conv)).size === 4, 'four members at once: four conversations at the same time');
}

// ---------------------------------------------------------------- the block, and what stands there when the reading broke off
{
  const items = [
    { q: { q: 'near', place: 'base' }, lines: ['기지 둘레', '[지금 기억 · 상자 2개]', '- 상자 가', '- 상자 나', '[목표 끝 1]', '[e:9] 막힘'].map((text, i) => ({ text, t: null, recs: [], fails: i === 5 ? [9] : [] })) },
    { q: { q: 'goal', key: 'g:farm' }, lines: ['g:farm: 시도 2', '- 1분 전 [r:s.8] 막힘', '  · 판단 물뿌리개 없음', '- 2분 전 [r:s.7] 막힘'].map((text, i) => ({ text, t: null, recs: [], fails: i === 1 ? [8] : i === 3 ? [7] : [] })) },
  ];
  const log = [{ q: 'near', target: 'base', hits: 3 }, { q: 'goal', target: 'g:farm', hits: 2 }, { q: 'about', target: 'o:1', hits: 5, sent: false }];
  const b = F.readBlock({ found: '답', lines: ['1.4', '2.3', '2.9', '7.1', 'x', '1.6-1.8'] }, items, log);
  ok(b.block.includes('{"q":"near","place":"base"}\n[지금 기억 · 상자 2개]\n- 상자 나\n[e:9] 막힘\n{"q":"goal","key":"g:farm"}\n- 1분 전 [r:s.8] 막힘\n  · 판단 물뿌리개 없음\n'), 'a "- " line comes with its section, an indented one with its own line, as they are on record', b.block);
  ok(b.lines_n === 3 && b.lines_bad === 4, 'numbers that name no line are left out and counted', JSON.stringify(b));
  ok(JSON.stringify(b.failRefs) === '[{"id":9},{"id":8}]', 'failRefs: the failures in the lines given, not the others found', JSON.stringify(b.failRefs));
  ok(b.block.includes('찾아본 질의: near base(3) · goal g:farm(2)\n') && !b.block.includes('찾지 못했다') && b.block.endsWith('recall로 이어 찾는다.') && !F.readBlock({ found: 'x' }, items, log, false).block.includes('recall'), 'the queries looked up; no line of missing when lines are given; recall only when the member can search', b.block);
}
{
  for (const say of [{ decision: 'none' }, ANS()]) {
    const n = talk(say), blank = await runOf(mk(n.open));
    ok(blank.log.end === 'none' && blank.block === '' && n.seen.length === 1, `nothing to look up (${say.decision}): one call, no block`);
  }
  const late = await runOf(mk(talk(ASK(ev2), { decision: 'none' }).open));
  ok(late.log.end === 'answer' && late.block.includes('맞는 줄은 찾지 못했다.') && late.block.includes('찾아본 질의: '), 'none after a search: the member is told what was looked up', late.block);
  const t = talk(ASK(ev2), { ok: false, detail: 'timeout: claude 시간 넘김', detail_raw: 'raw' }), r = await runOf(mk(t.open));
  ok(r.log.end === 'error' && r.log.err.includes('timeout') && r.block.includes('(1) {"q":"follow","id":"e:2"}\n[e:2] ') && lastLog().err_raw === 'raw', 'a call failed after results: the last results as they came', r.block);
  const p = await runOf(mk(talk(ASK(ev2), { text: '글이 먼저, JSON 없음' }).open));
  ok(p.log.end === 'error' && p.log.err.startsWith('parse') && p.block.includes('[e:2] '), 'an answer that cannot be read: the same');
  for (const [open, what] of [[talk({ ok: false, detail: 'limit' }).open, 'the first call failed'], [null, 'no model'], [() => { throw new Error('boom'); }, 'the conversation would not open']]) {
    const x = await runOf(mk(open));
    ok(x.log.end === 'failed' && x.block === '[먼저 찾은 기억] 앞단이 이번에는 기억을 찾지 못했다. 필요하면 recall로 직접 찾는다.' && !x.log.queries && !x.failRefs.length, `${what}: one line, no query of the front's own`, x.block);
  }
  const twice = ASK(down, ev2), one = await runOf(mk(talk(twice, ANS({ found: 'x', lines: ['1.1-1.9', '2.1-2.9'] })).open));
  ok(one.log.lines_n > 2 && one.block.split('쓰러짐(').length === 2 && one.block.includes('\n{"q":"follow","id":"e:2"}\n[e:2] (위에 실음)\n'), 'a record two queries gave stands whole once, by its number under the second', one.block);
  const tight = await runOf(mk(talk(twice, ANS({ found: 'x', lines: ['1.1-1.9', '2.1-2.9'] })).open), { room: 500 });
  ok(tight.block.length <= 500 && tight.log.lines_n > 0 && tight.log.lines_left > 0 && tight.log.lines_n + tight.log.lines_left === one.log.lines_n && tight.block.includes(`근거 ${tight.log.lines_left}줄은 싣지 못함`), 'the picked lines go in as far as the member has room; how many did not is said', tight.block);
  const small = await runOf(mk(talk(ASK(ev2), { ok: false, detail: 'x' }).open), { room: 300 });
  ok(small.block.length <= 420 && small.block.includes('싣지 않음') && !small.failRefs.length, 'results as they came go in only as far as the member has room', small.block);
}

// ---------------------------------------------------------------- plan.mjs with the front
{
  const { createPlan } = await import('../plan.mjs');
  const turnOf = async (front) => {
    const turns = [];
    const plan = createPlan({
      MEMBERS: { gemini: { cli: 'codex', name: 'Gemini' } }, cfg: { aiPlayers: path.join(T, 'AIPlayers'), recall: true, prefetchTtlMin: 30 },
      call: async (m, brief, turn) => { turns.push(turn); return { ok: true, text: '{"decision":"hold"}', ms: 1, detail: '' }; },
      game, briefFor: () => 'BRIEF', busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 0 }) },
      log: () => {}, recallLog: () => {}, front,
    });
    await plan(makePlanBody({ member: 'gemini', world: W, report_id: 1, goal_rev: 1, report: R, goal_facts: goalFrom(R), events_facts: eventsFrom(R) }), Date.now());
    return turns[0];
  };
  const without = await turnOf(null), t = talk(ASK(ev2), ANS({ found: '동굴에서', lines: ['1.1'] }));
  const off = await turnOf(mk(t.open, { env: { MEM_FRONT: '0' } }));
  ok(off === without && !t.seen.length && !without.includes('[먼저 찾은 기억]'), 'the front off: the turn without it');
  const withIt = await turnOf(mk(t.open));
  ok(withIt.includes('[먼저 찾은 기억]') && withIt.includes('풀이(앞단의 해석): 동굴에서') && withIt.includes('\n[e:2] '), 'the block goes into the member\'s turn', withIt);
}

// ---------------------------------------------------------------- switches
{
  const onf = mk(none.open); ok(onf.on() && onf.chatOn(), 'MEM_FRONT=1: on, chat lines on');
  fs.writeFileSync(path.join(LOGS, 'mem-front.off'), ''); ok(!onf.on(), 'mem-front.off: off without restart'); fs.rmSync(path.join(LOGS, 'mem-front.off'));
  ok(!F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '0' }, cfg: { memFront: true }, readKey: false }).on(), 'MEM_FRONT=0 wins over config memFront');
  const t = talk(ANS()); await runOf(mk(t.open, { env: { MEM_FRONT_CHAT: '0' } }), { report: hostRep([{ who: 'Luminous', text: '앞의 말' }, { host: true, to_me: true, text: '@Gemini 전에 뭐 했어?' }]) });
  ok(!t.seen[0].turn.includes('[바로 앞 대화]'), 'MEM_FRONT_CHAT=0: no chat lines in the turn');
  mk(none.open).skip({ member: 'gemini', world: W, reportId: 9, report: R, ...side(R), why: 'aborted' });
  ok(lastLog().skipped === 'aborted', 'a decision the front did not run on: one log line');
}
{
  // the decision line puts the why first and keeps to 160 chars
  const longPlan = 'set place Torch 6 base → gather Wood 10 → craft WoodenWorkBench 1 → place WoodenWorkBench base → gather CopperOre 20 → smelt CopperBar 10 → craft CopperMiningPick 1';
  const dlRep = { timeline: [{ kind: 'my_decision', report: 1, ago_s: 1, what: longPlan, why: '횃불이 없어 기지가 어둡고 슬라임이 들어온다' }] };
  const dlShortRep = { timeline: [{ kind: 'my_decision', report: 1, ago_s: 1, what: 'keep', why: '짧다' }] };
  const dl = F.decisionLine(goalFrom(dlRep));
  ok(dl.length <= F.GATE_DECISION_MAX && dl.startsWith('횃불이 없어 기지가 어둡고 슬라임이 들어온다 ← set place Torch 6 base') && F.decisionLine(goalFrom(dlShortRep)) === 'keep — 짧다', 'decisionLine: the why first, then the plan, within 160; a short one as it is', dl);
  // MEM_FRONT_GATE_DECISION=0 wins over the config; the .off file turns it off; neutral input names no member
  const gd = (env, cfg = {}) => F.createFront({ cfg, logsDir: LOGS, env: { MEM_FRONT: '1', ...env }, readKey: false }).status().gate_decision === true;
  ok(gd({}, { memFrontGateDecision: true }) && !gd({ MEM_FRONT_GATE_DECISION: '0' }, { memFrontGateDecision: true }) && gd({ MEM_FRONT_GATE_DECISION: '1' }) && !gd({}), 'gate decision switch: config on, MEM_FRONT_GATE_DECISION=0 wins over it, =1 on, default off');
  fs.writeFileSync(path.join(LOGS, 'mem-front-gate-decision.off'), '');
  ok(!gd({ MEM_FRONT_GATE_DECISION: '1' }), 'gate decision switch: logs/mem-front-gate-decision.off turns it off');
  fs.rmSync(path.join(LOGS, 'mem-front-gate-decision.off'));
  ok(F.gateRequest({ member: 'gemini', host: 'L', utt: 'u', neutral: true, decision: 'd' }).input.endsWith(`\n${F.NEUTRAL}의 바로 앞 판단(목표와 까닭): d`), 'gate decision: the neutral input names no member');
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
