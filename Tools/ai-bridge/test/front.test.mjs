// front.test.mjs — the memory front (front.mjs) without network or CLI: the verdict, the host's words, the chat lines,
// the size cap, query slots, fallbacks (gate error → need, query error / busy / parse → no block, self-filtered),
// the block, and plan.mjs: front off (or absent) sends the same turn as the plan.mjs of 3402e958, byte for byte.
// B2 (2026-11-15): memFrontAll — the situation path (input, questions, flips, thresholds, state block, turn), D1 parallel
// and serial, the one system, fallback queries per trigger, situation reuse, smelt_overlap, QUERY_GEN.MAX_ALL, and "all off
// = the front of 430ab7db" (prompt and block bytes, log rows after field renaming and timing removal).
// Run: node test/front.test.mjs   (KG_DATA for the game graph; a small temp world)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath, pathToFileURL } from 'node:url';
import * as F from '../front.mjs';
import { normalizeFrontLog } from './front-log.mjs';
import { findGame, linksFollow } from '../memgraph.mjs';
// memall (review-merge 중-2): the memgraph links are off by default and follow the front's new path in plan.mjs; the
// front checks below build their own contexts, so the links on here (the plan checks at the end set them per decision)
linksFollow(true);
import { createSelector } from '../select.mjs';
import { vitalsFrom, goalFrom, eventsFrom, goalFacts, gearFacts, stockFacts, makePlanBody } from './report-fixture.mjs';
const side = (r, member = null) => ({ goalFacts: goalFrom(r), eventsFacts: eventsFrom(r, {}, { member }) });

const HERE = path.dirname(fileURLToPath(import.meta.url));
const BR = path.resolve(HERE, '..');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${String(extra).slice(0, 400)}` : ''}`); } else console.log(`  [OK] ${what}`); };

// ---------------------------------------------------------------- verdict
const v = (p, g, u = '안녕', okk = true) => F.verdict({ ok: okk, pPast: p, pGame: g }, u);
ok(v(0.5, 0).need && v(0.5, 0).why === 'past', 'past >= 0.5 → need (default since review 1, user decision)');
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
ok(cl.length === 3 && cl[0].startsWith('Gemini(나): 구리') && !cl.some((l) => l.includes('하나 더')), 'chat lines: the lines before, the utterance left out', JSON.stringify(cl));
{ const r12c = { wake: { trigger: 'host_said' }, recent: { chat: Array.from({ length: 12 }, (_, i) => ({ id: i + 1, who: 'a', text: `l${i}` })) } };
  ok(F.chatLines(eventsFrom(r12c), 'x').length === F.CHAT_LINES, `chat lines: at most ${F.CHAT_LINES}`); }

// ---------------------------------------------------------------- size cap
const head = '지금: 플레이 0.5시간';
const parts = ['(1) {"q":"a"}\n' + 'x'.repeat(100), '(2) {"q":"b"}\n' + Array.from({ length: 400 }, (_, i) => `줄 ${i} ${'가'.repeat(20)}`).join('\n'), '(3) {"q":"c"}\n' + 'y'.repeat(50)];
const sp = F.splitParts([head, ...parts].join('\n'));
ok(sp.head === head && sp.parts.length === 3 && sp.parts[1].startsWith('(2)'), 'splitParts: head and one part per query');
const capped = F.capParts(sp.head, sp.parts, 2000);
ok(capped.text.length <= 2000 && capped.cut > 0 && capped.text.includes('줄임:') && capped.text.includes('x'.repeat(100)) && capped.text.includes('y'.repeat(50)), 'capParts: under the cap, the big part cut and marked, the small ones whole', `${capped.text.length} ${capped.cut}`);
ok(F.capParts(head, parts.slice(0, 1), 2000).cut === 0, 'capParts: under the cap nothing is cut');

// ---------------------------------------------------------------- review 1: gate shape, when keeps the newest, the cap is exact
ok(F.gateValues({ answers: [{ name: 'kind', probabilities: [{ value: 'past', probability: 0.8 }, { value: 'now', probability: 0.2 }] }, { name: 'game', probability: 0.1 }] })?.pPast === 0.8, 'gateValues: numbers read');
ok(F.gateValues({ answers: [] }) === null && F.gateValues({ answers: [{ name: 'kind', probabilities: [{ value: 'past', probability: '0.8' }] }, { name: 'game', probability: 0.1 }] }) === null
  && F.gateValues({ answers: [{ name: 'kind', probabilities: [{ value: 'past', probability: 0.9 }] }] }) === null, 'gateValues: empty answers, a string probability, no game → null (an error: need)');
{
  const whenPart = ['(1) {"q":"when","ago_min":[60,0]}', '60분 전~방금: 사건 300개, 시간순', ...Array.from({ length: 300 }, (_, i) => `[e:${i}] ${300 - i}분 전 일 ${'가'.repeat(30)}`)].join('\n');
  const c = F.cutPart(whenPart, 1500, 'when');
  ok(c.text.length <= 1500 && c.text.startsWith('(1) {"q":"when"') && c.text.includes('시간순') && c.text.includes('[e:299]') && !c.text.includes('[e:0]') && c.text.includes('앞쪽(오래된)'), 'when: the query and summary lines, then the newest lines; the oldest cut', c.text.slice(0, 200));
  const aboutPart = ['(2) {"q":"about"}', ...Array.from({ length: 300 }, (_, i) => `줄 ${i} ${'나'.repeat(30)}`)].join('\n');
  const a = F.cutPart(aboutPart, 1500, 'about');
  ok(a.text.length <= 1500 && a.text.includes('줄 0 ') && !a.text.includes('줄 299'), 'about: the first lines kept (as before)');
  const nr = F.cutPart(aboutPart, 1500, 'about', false);
  ok(!nr.text.includes('recall'), 'recall off: the cut mark says nothing of recall');
  ok(!F.blockOf([{ q: 'when' }], 'x', false).includes('recall') && F.blockOf([{ q: 'when' }], 'x').includes('recall로 더 찾는다'), 'block: the recall hint only when the decision can search');
  ok(F.blockOf(Array.from({ length: 6 }, () => ({ q: 'find', text: '가'.repeat(200) })), '').length < 600, 'block head: the query list is cut');
  // random: the whole block never over the cap
  let over = 0, worst = 0;
  const rnd = (n) => Math.floor(Math.random() * n);
  for (let t = 0; t < 400; t++) {
    const kinds = ['when', 'about', 'find', 'game', 'near', 'goal'];
    const qs = Array.from({ length: 1 + rnd(6) }, () => ({ q: kinds[rnd(6)], text: '가'.repeat(rnd(120)) }));
    const head = '지금: ' + '다'.repeat(rnd(300));
    const parts = qs.map((q, i) => [`(${i + 1}) ${JSON.stringify(q)}`, ...Array.from({ length: rnd(400) }, () => '라'.repeat(rnd(200)))].join('\n'));
    const max = 1000 + rnd(20000);
    const room = max - F.blockOf(qs, '').length;
    const block = F.blockOf(qs, F.capParts(head, parts, room, qs.map((q) => q.q)).text);
    if (block.length > max) { over++; worst = Math.max(worst, block.length - max); }
  }
  ok(over === 0, 'random 400: the block never over the cap', `over ${over}, worst +${worst}`);
}
// ---------------------------------------------------------------- createFront without call & query_gen_err_raw logging
{
  const fl = fs.mkdtempSync(path.join(os.tmpdir(), 'front-err-'));
  const f0 = F.createFront({ logsDir: fl, env: { MEM_FRONT: '1' }, gate: async () => ({ ok: true, pPast: 0.9, pGame: 0, ms: 1, ps: { past: 0.9 } }), readKey: false });
  ok(!('cli' in f0.status()) && !('MODEL' in F.QUERY_GEN) && !('EFFORT' in F.QUERY_GEN), 'front: no cli field in status(), no MODEL/EFFORT in QUERY_GEN');
  const fErr = F.createFront({ logsDir: fl, env: { MEM_FRONT: '1', MEM_FRONT_FALLBACK: '0' }, gate: async () => ({ ok: true, pPast: 0.9, pGame: 0, ms: 1, ps: { past: 0.9 } }), call: async () => ({ ok: false, text: '', ms: 7, err: 'not logged in: claude 토큰이 만료됨', detail_raw: 'exit 1; 401 raw tail' }), readKey: false });
  const rErrRep = hostRep([{ who: 'Luminous', host: true, to_me: true, text: '@Gemini 전에 어디 갔어?' }]);
  const rErr = await fErr.run({ member: 'gemini', name: 'Gemini', world: 'c'.repeat(32), reportId: 9, ctx: { store: { rows: () => [], meta: () => ({ hostName: 'Luminous' }) }, play: 100, tile: null, view: null, game: null }, report: rErrRep, ...side(rErrRep) });
  const lines = fs.readFileSync(path.join(fl, 'front.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
  ok(rErr.block === '' && rErr.log.query_gen_err === 'not logged in: claude 토큰이 만료됨' && rErr.log.query_gen_err_raw === 'exit 1; 401 raw tail' && lines.at(-1).query_gen_err_raw === 'exit 1; 401 raw tail', 'front.jsonl keeps query_gen_err_raw when call fails with detail_raw');
  fs.rmSync(fl, { recursive: true, force: true });
}

// ---------------------------------------------------------------- slots
{
  const s = F.slots(2);
  const a = await s.acquire(10), b = await s.acquire(10);
  const t0 = Date.now(); const c = await s.acquire(50);
  ok(a && b && !c && Date.now() - t0 >= 45, 'slots: the third waits and gives up after its time');
  const d = s.acquire(1000); s.release(); ok(await d, 'slots: a release hands the slot to the one waiting');
  s.release(); s.release(); ok(s.used === 0, 'slots: all released');
}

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
const answer = (o) => ({ ok: true, text: JSON.stringify(o), ms: 5, err: '' });
const mk = (gate, call, env = { MEM_FRONT: '1' }) => F.createFront({ logsDir: LOGS, env, gate: async () => gate, call });
const G = (p, g) => ({ ok: true, pPast: p, pGame: g, ms: 1, ps: { past: p } });
const R = hostRep([{ who: 'Luminous', host: true, to_me: true, text: '@Gemini 전에 쓰러진 데 어디야?' }]);
const runOf = (f, report = R) => f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 7, ctx, report, ...side(report), vitalsFacts: vitalsFrom(report) });
{
  const f = mk(G(0.1, 0.1), async () => { throw new Error('must not be called'); });
  const r = await runOf(f, hostRep([{ host: true, to_me: true, text: '@Gemini 안녕' }]));
  ok(r.block === '' && r.log.need === false, 'gate no → no query call, no block');
}
{
  let seen = null;
  const f = mk(G(0.95, 0.1), async (sys, turn) => { seen = { sys, turn }; return answer({ decision: 'recall', recall: [{ q: 'when', ago_min: [60, 0], kind: 'down' }, { q: 'game', op: 'how', target: '구리 곡괭이' }], why: 'w' }); });
  const r = await runOf(f);
  ok(seen && seen.sys.includes('[게임 물건 이름] 목록') && seen.turn.trim().endsWith('@Gemini 전에 쓰러진 데 어디야?'), 'The query model gets the instruction and the utterance comes last');
  // Shared static system prompt across members and discoveries; character name, game summary, and known names live in turn.
  ok(!seen.sys.includes('\n[게임 물건 이름]') && !/\no:1500 /.test(seen.sys) && seen.turn.includes('\n[게임 물건 이름] 이 캐릭터가 본 범위') && /\no:1500 /.test(seen.turn) && seen.turn.includes('\n캐릭터: Gemini'), 'names and character name in the turn, not in the system', seen.turn.slice(0, 400));
  ok(!seen.sys.includes('\n[본 게임 지식 요약]\n') && !seen.sys.includes('본 적 있는 제작대') && seen.turn.includes('\n[본 게임 지식 요약]\n') && seen.turn.includes('본 적 있는 제작대') && seen.turn.startsWith('memory_index'), 'the index game section in the turn, memory_index first in the turn');
  ok(r.log.sys_chars === seen.sys.length && /^[0-9a-f]{8}$/.test(r.log.sys_hash) && r.log.turn_chars === seen.turn.length, 'log: system chars/hash, turn chars');
  {
    // New events, chat, another member name, or new seen objects keep the shared system byte-identical (only turn changes).
    const ctxNow = () => context({ root: path.join(T, 'AIPlayers'), world: W, member: 'gemini', game, index: new MemIndex(dir, game), tile: null });
    const p1 = F.queryParts(ctx, 'Gemini', '안녕'), a = p1.system;
    // review 1 F3: events that change the index head line (play hours 0.2 → 1.1, a new enemy kind and place) and the
    // rows' relative times — none of it may reach the system
    fs.appendFileSync(path.join(dir, 'events.jsonl'), [
      ev(3, 'chat', 3900, ['p:Luminous'], { role: 'host', from: 'Luminous', text: '@Gemini 고마워' }, null, 'host'),
      ev(4, 'fight', 4000, ['enemy:MushroomEnemy', 'cell:2,3', 'area:Larva'], { secs: 5, enemies: { MushroomEnemy: 1 }, with: [], downs: 0, c: { hp: 100, tlv: 1, wlv: 1, alv: 0 } }),
    ].join('\n') + '\n');
    const p2 = F.queryParts(ctxNow(), 'Gemini', '다른 말', { chat: ['Luminous: 고마워'] });
    const pOther = F.queryParts(ctxNow(), 'Claude', '다른 말');
    ok(p2.turn.split('\n')[0] !== p1.turn.split('\n')[0] && p2.turn.includes('Luminous: 고마워'), 'the new events change the index head line in the turn', p2.turn.split('\n')[0]);
    ok(p2.system === a && pOther.system === a && a === F.querySystemAll('Gemini') && pOther.turn.includes('\n캐릭터: Claude') && !/플레이 [0-9.]+시간/.test(a) && !a.includes('Gemini') && !a.includes('Claude') && !a.includes('o:1500'), 'new events, chat, and different members share byte-equal system');
    // review 1 F2: tied stations (o:4004 furnace and o:4009 table saw, 3 recipes each) in two known.json orders
    fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: [3050, 1500, 4009, 4004], heldId: [] }));
    const tTie = F.queryParts(ctxNow(), 'Gemini', '안녕');
    fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: [4004, 1500, 3050], heldId: [4009] }));
    const tTie2 = F.queryParts(ctxNow(), 'Gemini', '안녕');
    ok(tTie.system === a && tTie2.system === a && tTie.turn.includes('o:4004') && tTie.turn.includes('o:4009') && tTie2.turn === tTie.turn, 'known.json in another order (tied stations, names): identical system and deterministic turn');
    fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: [3050, 1500, 3000], heldId: [] }));
    const pNew = F.queryParts(ctxNow(), 'Gemini', '안녕');
    ok(pNew.system === a && pNew.turn !== p1.turn && pNew.turn.includes('o:3000'), 'a new seen object keeps the shared system unchanged and updates the turn');
    fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: [3050, 1500], heldId: [] }));
    fs.writeFileSync(path.join(dir, 'events.jsonl'), fs.readFileSync(path.join(dir, 'events.jsonl'), 'utf8').split('\n').filter((l) => l && !/"id":[34],/.test(l)).join('\n') + '\n');
    // review 1 F4: the split leaves every other section head in the turn and only the game section in the system
    ok(['\n적\n', '\n장소\n'].every((h) => p1.turn.includes(h)) && !/\n(적|장소|동료)\n/.test(a), 'split: the other section heads stay in the turn');
  }
  {
    // If memoryIndex throws while building the prompt, log the error and hold no query slot.
    const bad = { ...ctx, store: { ...ctx.store, meta: () => ctx.store.meta(), rows: () => null } };
    const f1 = mk(G(0.95, 0.1), async () => answer({ decision: 'recall', recall: [], why: 'w' }));
    const r1 = await f1.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 9, ctx: bad, report: R, ...side(R) });
    const r2 = await f1.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 10, ctx: bad, report: R, ...side(R) });
    ok(!!r1.log.error && !!r2.log.error && f1.slots.used === 0, 'the parts throw: error logged, the slot count back at 0', `${r1.log.error} used=${f1.slots.used}`);
  }
  ok(r.block.startsWith('[미리 찾은 기억·게임 지식]') && r.block.includes('관계없으면 쓰지 않는다') && r.block.includes('"kind":"down"'), 'the block: the header, the rule, the queries and results', r.block.slice(0, 300));
  ok(r.log.queries.length === 2 && r.log.inject_chars === r.block.length, 'log: queries and injected chars');
}
{
  // a big result (many events): count cap bounds entries; safety net cuts if cap is set low; cap off keeps whole result
  const many = Array.from({ length: 400 }, (_, i) => ev(10 + i, 'fight', 200 + i, ['enemy:Caveling', 'cell:-5,7', 'area:Slime'], { secs: 3, enemies: { Caveling: 1 }, with: [], downs: 0, c: { hp: 100, tlv: 1, wlv: 1, alv: 0 } }));
  fs.appendFileSync(path.join(dir, 'events.jsonl'), many.join('\n') + '\n');
  const ctx2 = context({ root: path.join(T, 'AIPlayers'), world: W, member: 'gemini', game, index: new MemIndex(dir, game), tile: null });
  const f = mk(G(0.95, 0), async () => answer({ recall: [{ q: 'find', text: 'Caveling' }, { q: 'find', text: '동굴' }, { q: 'when', ago_min: [600, 0] }] }), { MEM_FRONT: '1', MEM_FRONT_SAFE_MAX: String(F.INJECT_MAX), MEM_FRONT_N: 'find:off,when:off' });
  const r = await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 8, ctx: ctx2, report: R, ...side(R) });
  ok(r.block.length <= F.INJECT_MAX && r.log.cut_chars > 0 && r.block.includes('줄임:'), `big results: block <= ${F.INJECT_MAX}, cut marked`, `${r.block.length} cut ${r.log.cut_chars} result ${r.log.result_chars}`);
  // B2: the cap off (MEM_FRONT_SAFE_MAX=off, count off): the whole result, nothing cut, on both speech and situation paths
  for (const env of [{ MEM_FRONT: '1', MEM_FRONT_SAFE_MAX: 'off', MEM_FRONT_N: 'find:off,when:off' }, { MEM_FRONT: '1', MEM_FRONT_SAFE_MAX: 'off', MEM_FRONT_N: 'find:off,when:off', MEM_FRONT_ALL: '1' }]) {
    const fo = F.createFront({ logsDir: LOGS, env, gate: async () => G(0.95, 0), call: async () => answer({ recall: [{ q: 'find', text: 'Caveling' }, { q: 'find', text: '동굴' }, { q: 'when', ago_min: [600, 0] }] }) });
    const repCap = env.MEM_FRONT_ALL ? { wake: { trigger: 'periodic' }, timeline: [], state: { work: { goal_now: { text: '구리', by: 'me' } }, body: { me: {} } }, recent: {} } : R;
    const ro = await fo.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 8, ctx: ctx2, report: repCap, ...side(repCap) });
    ok(ro.block.length > F.INJECT_MAX && !ro.log.cut_chars && !ro.block.includes('줄임:') && ro.log.inject_max === 0 && ro.log.inject_chars === ro.block.length && ro.log.result_chars <= ro.block.length, `cap off (safe off, count off${env.MEM_FRONT_ALL ? ', situation' : ''}): the whole result in the block, nothing cut`, `${ro.block.length} ${ro.log.cut_chars} ${ro.log.error || ''}`);
  }
}
{
  const f = mk(G(0, 0, '안녕'), null);
  const g = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => ({ ok: false, err: 'timeout', pPast: 1, pGame: 1, ms: 2000 }), call: async () => answer({ recall: [] }) });
  const r = await runOf(g);
  ok(r.log.need === true && r.log.why === 'gate-error' && r.log.self_filtered === true && r.block === '', 'gate error → need; empty query list → no block (self-filtered)');
  void f;
}
{
  const f = mk(G(0.9, 0), async () => ({ ok: false, text: '', ms: 8000, err: 'timeout' }), { MEM_FRONT: '1', MEM_FRONT_FALLBACK: '0' });
  const r = await runOf(f); ok(r.block === '' && r.log.query_gen_err === 'timeout', 'Query generation timeout (fallback off) → no block');
  const p = mk(G(0.9, 0), async () => answer({ nope: 1 }), { MEM_FRONT: '1', MEM_FRONT_FALLBACK: '0' });
  const rp = await runOf(p); ok(rp.block === '' && rp.log.query_gen_err === 'parse', 'Query response without recall (fallback off) → no block (parse)');
  const t = mk(G(0.9, 0), async () => { throw new Error('boom'); });
  const rt = await runOf(t); ok(rt.block === '' && /boom/.test(rt.log.error || ''), 'a throw inside → no block, logged');
}
{
  let live = 0, peak = 0;
  const f = mk(G(0.9, 0), async () => { live++; peak = Math.max(peak, live); await new Promise((r) => setTimeout(r, 80)); live--; return answer({ recall: [{ q: 'when', ago_min: [10, 0] }] }); }, { MEM_FRONT: '1', MEM_FRONT_REUSE_SEC: '0' });
  await Promise.all([1, 2, 3, 4].map(() => runOf(f)));
  ok(peak === F.QUERY_GEN.MAX_ALL, `Query calls at once: at most ${F.QUERY_GEN.MAX_ALL}`, `peak ${peak}`);
}
{
  // Skip query generation if waiting leaves less than MIN_LEFT_MS (with cache warming off to saturate all 3 slots directly).
  const f = mk(G(0.9, 0), async () => { await new Promise((r) => setTimeout(r, F.QUERY_GEN.TIMEOUT_MS - F.QUERY_GEN.MIN_LEFT_MS + 500)); return answer({ recall: [] }); }, { MEM_FRONT: '1', MEM_FRONT_REUSE_SEC: '0', MEM_FRONT_FALLBACK: '0', MEM_FRONT_CACHE_WARM_SEC: '0' });
  const rs = await Promise.all([1, 2, 3, 4].map(() => runOf(f)));
  ok(rs.filter((r) => r.log.query_gen_err === 'busy').length === 1, 'fourth call waits, then gives up (busy) instead of starting with too little time');
  // Cold cache serial warming: first call warms alone, subsequent concurrent calls wait then run in parallel.
  {
    let clock = 1_000_000, live = 0, callIndex = 0;
    const timeline = [];
    const fc = F.createFront({
      logsDir: LOGS,
      env: { MEM_FRONT: '1', MEM_FRONT_REUSE_SEC: '0', MEM_FRONT_FALLBACK: '0' },
      gate: async () => G(0.9, 0),
      now: () => clock,
      call: async () => {
        const idx = ++callIndex;
        live++;
        timeline.push({ idx, ev: 'start', live });
        await new Promise((r) => setTimeout(r, 60));
        timeline.push({ idx, ev: 'end', live });
        live--;
        return answer({ recall: [{ q: 'when', ago_min: [10, 0] }] });
      },
    });
    ok(fc.status().cache_warm_s === F.QUERY_GEN.CACHE_WARM_MS / 1000 && F.QUERY_GEN.CACHE_WARM_MS === 270000,
      'default cache_warm_s is 270s (4m30s)');
    // 1) Cold batch of 3: call #1 runs alone (live=1) and ends before #2/#3 start in parallel (live=2)
    const coldRes = await Promise.all([1, 2, 3].map(() => runOf(fc)));
    const end1 = timeline.findIndex((e) => e.idx === 1 && e.ev === 'end');
    const start2 = timeline.findIndex((e) => e.idx === 2 && e.ev === 'start');
    const start3 = timeline.findIndex((e) => e.idx === 3 && e.ev === 'start');
    const warmPeakAfter = Math.max(...timeline.slice(end1 + 1).map((e) => e.live));
    ok(coldRes.every((r) => !r.log.query_gen_err) && end1 >= 0 && start2 > end1 && start3 > end1 && warmPeakAfter === 2,
      'cold cache serializes first warming call then runs waiting calls in parallel', JSON.stringify(timeline));
    // 2) Warm batch of 3 within 270s window: all 3 start immediately in parallel (live=3)
    timeline.length = 0; callIndex = 0;
    clock += 60_000;
    const warmRes = await Promise.all([1, 2, 3].map(() => runOf(fc)));
    const warmPeak = Math.max(...timeline.map((e) => e.live));
    ok(warmRes.every((r) => !r.log.query_gen_err) && warmPeak === 3,
      'warm cache runs concurrent calls immediately in parallel without waiting', JSON.stringify(timeline));
    // 3) Expired cache window (>270s): re-warms serially again
    timeline.length = 0; callIndex = 0;
    clock += F.QUERY_GEN.CACHE_WARM_MS + 1;
    const expRes = await Promise.all([1, 2, 3].map(() => runOf(fc)));
    const expEnd1 = timeline.findIndex((e) => e.idx === 1 && e.ev === 'end');
    const expStart2 = timeline.findIndex((e) => e.idx === 2 && e.ev === 'start');
    ok(expRes.every((r) => !r.log.query_gen_err) && expEnd1 >= 0 && expStart2 > expEnd1,
      'expired cache window serializes first warming call again', JSON.stringify(timeline));
  }
  // Failed / throwing warming call cleans up via finally (no deadlock, no leaked slot) and AbortSignal cancels waiter cleanly.
  {
    let n = 0;
    const ff = F.createFront({
      logsDir: LOGS,
      env: { MEM_FRONT: '1', MEM_FRONT_REUSE_SEC: '0', MEM_FRONT_FALLBACK: '0' },
      gate: async () => G(0.9, 0),
      call: async () => {
        n++;
        await new Promise((r) => setTimeout(r, 40));
        if (n === 1) throw new Error('warm boom');
        return answer({ recall: [{ q: 'when', ago_min: [10, 0] }] });
      },
    });
    const [rFail, rNext] = await Promise.all([runOf(ff), runOf(ff)]);
    ok(/warm boom/.test(rFail.log.error || '') && !rNext.log.query_gen_err && rNext.block && ff.slots.used === 0,
      'throwing warming call cleans up in finally so waiting call succeeds and no slot leaks', JSON.stringify({ f: rFail.log.error, n: rNext.log.query_gen_err, used: ff.slots.used }));

    // Failed warming call with 2+ concurrent waiters must re-serialize (maxConcurrent === 1) until one succeeds;
    // parse errors must NOT mark the cache warm.
    let serLive = 0, serPeakBeforeWarm = 0, serIdx = 0;
    const fSer = F.createFront({
      logsDir: LOGS,
      env: { MEM_FRONT: '1', MEM_FRONT_REUSE_SEC: '0', MEM_FRONT_FALLBACK: '0' },
      gate: async () => G(0.9, 0),
      call: async () => {
        const my = ++serIdx;
        serLive++;
        if (my <= 3) serPeakBeforeWarm = Math.max(serPeakBeforeWarm, serLive);
        await new Promise((r) => setTimeout(r, 35));
        serLive--;
        if (my === 1) return { ok: false, text: '', ms: 35, err: 'timeout' };
        if (my === 2) return { ok: true, text: 'not valid json', ms: 35, err: '' };
        return answer({ recall: [] });
      },
    });
    const serRes = await Promise.all([1, 2, 3, 4].map(() => runOf(fSer)));
    ok(serPeakBeforeWarm === 1
      && serRes.filter((r) => r.log.query_gen_err === 'timeout').length === 1
      && serRes.filter((r) => r.log.query_gen_err === 'parse').length === 1
      && serRes.filter((r) => !r.log.query_gen_err && r.log.self_filtered === true).length === 2,
      'failed / parse-error warming calls keep concurrent waiters serialized (peak 1) until a valid response warms the cache',
      JSON.stringify({ serPeakBeforeWarm, errs: serRes.map((r) => r.log.query_gen_err || 'ok') }));

    let releaseWarm;
    const warmGate = new Promise((res) => { releaseWarm = res; });
    const fa = F.createFront({
      logsDir: LOGS,
      env: { MEM_FRONT: '1', MEM_FRONT_REUSE_SEC: '0', MEM_FRONT_FALLBACK: '0' },
      gate: async () => G(0.9, 0),
      call: async () => { await warmGate; return answer({ recall: [] }); },
    });
    const rAll = hostRep([{ who: 'Luminous', host: true, to_me: true, text: '@모두 전에 쓰러진 데 어디야?' }]);
    const ac = new AbortController();
    const p1 = fa.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 1, ctx, report: rAll, ...side(rAll) });
    await new Promise((r) => setTimeout(r, 20));
    const p2 = fa.run({ member: 'claude', name: 'Claude', world: W, reportId: 2, ctx, report: rAll, ...side(rAll), signal: ac.signal });
    setTimeout(() => ac.abort(), 30);
    const rAborted = await p2;
    releaseWarm();
    const rWarmer = await p1;
    ok(rAborted.log.query_gen_err === 'aborted' && !rWarmer.log.query_gen_err && fa.slots.used === 0,
      'AbortSignal cancels cold-warming waiter promptly without affecting warmer', JSON.stringify({ ab: rAborted.log.query_gen_err, w: rWarmer.log.query_gen_err, used: fa.slots.used }));

    let releaseSlow;
    const slowGate = new Promise((res) => { releaseSlow = res; });
    const ft = F.createFront({
      logsDir: LOGS,
      env: { MEM_FRONT: '1', MEM_FRONT_REUSE_SEC: '0', MEM_FRONT_FALLBACK: '0', MEM_FRONT_QUERY_SEC: '3' },
      gate: async () => G(0.9, 0),
      call: async () => { await slowGate; return answer({ recall: [] }); },
    });
    const ps1 = ft.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 3, ctx, report: rAll, ...side(rAll) });
    await new Promise((r) => setTimeout(r, 20));
    const ps2 = ft.run({ member: 'claude', name: 'Claude', world: W, reportId: 4, ctx, report: rAll, ...side(rAll) });
    const rTimed = await ps2;
    releaseSlow();
    await ps1;
    ok(rTimed.log.query_gen_err === 'busy' && ft.slots.used === 0,
      'cold-warming waiter gives up as busy when warmer exceeds lim - MIN_LEFT_MS', JSON.stringify({ err: rTimed.log.query_gen_err, wait: rTimed.log.wait_ms, used: ft.slots.used }));
  }
  const u = mk(G(0.9, 0), async () => ({ ...answer({ recall: [{ q: 'when', ago_min: [10, 0] }] }), usage: { in: 10, out: 5, cost_usd: 0.01 } }));
  const ru = await runOf(u); ok(ru.log.query_gen_usage?.cost_usd === 0.01, 'Query model usage in the log');
  const nr = await mk(G(0.9, 0), async () => answer({ recall: [{ q: 'when', ago_min: [10, 0] }] })).run({ member: 'gemini', name: 'Gemini', world: W, reportId: 9, ctx, report: R, ...side(R), recallOk: false });
  ok(nr.block && !nr.block.includes('recall'), 'recallOk false: no recall hint in the block');
  const sk = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => G(0, 0) });
  sk.skip({ member: 'gemini', world: W, reportId: 10, report: R, ...side(R), why: 'aborted' });
  ok(fs.readFileSync(path.join(LOGS, 'front.jsonl'), 'utf8').trim().split('\n').some((l) => JSON.parse(l).skipped === 'aborted'), 'a skipped host_said decision: one log line');
  ok(!F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '0' }, cfg: { memFront: true }, readKey: false }).on(), 'MEM_FRONT=0 wins over config memFront');
  ok(F.createFront({ logsDir: LOGS, env: { MEM_FRONT_SAFE_MAX: '0' }, readKey: false }).status().safe_max === 'off' && F.createFront({ logsDir: LOGS, env: {}, cfg: { memFrontSafeMax: 'off' }, readKey: false }).status().safe_max === 'off' && F.createFront({ logsDir: LOGS, env: {}, cfg: { memFrontSafeMax: 0 }, readKey: false }).status().safe_max === 'off' && F.createFront({ logsDir: LOGS, env: { MEM_FRONT_SAFE_MAX: '500' }, readKey: false }).status().safe_max === F.SAFE_MAX
    && F.createFront({ logsDir: LOGS, env: { MEM_FRONT_SAFE_MAX: '9000' }, readKey: false }).status().safe_max === 9000 && F.createFront({ logsDir: LOGS, env: {}, cfg: { memFrontSafeMax: 12000 }, readKey: false }).status().safe_max === 12000
    && F.createFront({ logsDir: LOGS, env: {}, readKey: false }).status().safe_max === F.SAFE_MAX, 'cap: MEM_FRONT_SAFE_MAX, config memFrontSafeMax, default SAFE_MAX; 0 / off: no cap; 1..999: the default');
}
{
  const off = F.createFront({ logsDir: LOGS, env: {}, readKey: false }); ok(!off.on(), 'default: off');
  const onf = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, readKey: false }); ok(onf.on() && onf.chatOn(), 'MEM_FRONT=1: on, chat lines on');
  fs.writeFileSync(path.join(LOGS, 'mem-front.off'), ''); ok(!onf.on(), 'mem-front.off: off without restart'); fs.rmSync(path.join(LOGS, 'mem-front.off'));
  ok(!F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_CHAT: '0' }, readKey: false }).chatOn(), 'MEM_FRONT_CHAT=0: chat lines off');
  let turn = '';
  const nc = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_CHAT: '0' }, gate: async () => G(0.9, 0), call: async (s, t) => { turn = t; return answer({ recall: [] }); } });
  await runOf(nc, hostRep([{ who: 'Gemini(나)', is_me: true, text: '앞말' }, { host: true, to_me: true, text: '@Gemini 전에 뭐 했지' }]));
  ok(!turn.includes('[바로 앞 대화]'), 'chat lines off: not in the query turn');
  const lines = fs.readFileSync(path.join(LOGS, 'front.jsonl'), 'utf8').trim().split('\n');
  ok(lines.length >= 8 && lines.every((l) => { try { JSON.parse(l); return true; } catch { return false; } }), 'front.jsonl: one JSON line per front run');
}

// ---------------------------------------------------------------- frontfix A: N gate calls, averaged, shared
{
  const gm = F.gateMean([{ ok: true, pPast: 0.4, pGame: 0.2, ps: { past: 0.4, now: 0.6 } }, { ok: true, pPast: 0.6, pGame: 0.4, ps: { past: 0.6, now: 0.4 } }, { ok: false, err: 'timeout' }], 3);
  ok(gm.ok && gm.got === 2 && gm.n === 3 && Math.abs(gm.pPast - 0.5) < 1e-9 && Math.abs(gm.sdPast - 0.1) < 1e-9 && gm.ps.now === 0.5 && gm.err === 'timeout', 'gateMean: the mean and spread of the answers back, the failed one counted out', JSON.stringify(gm));
  const none = F.gateMean([{ ok: false, err: 'HTTP 429' }, null], 2);
  ok(!none.ok && none.got === 0 && none.err === 'HTTP 429', 'gateMean: none back → not ok (the verdict: need)');
  // the default input is the bytes of 4d1948e2 (member id); neutral has no name; chat lines go before
  const rq = F.gateRequest({ member: 'gemini', host: 'Luminous', utt: '안녕' });
  ok(rq.input === F.gateInput('gemini', 'Luminous', '안녕') && JSON.stringify(rq.questions) === JSON.stringify(F.gateQuestions('gemini')), 'gate request: default = the old input and questions');
  const rn = F.gateRequest({ member: 'gemini', host: 'Luminous', utt: '안녕', neutral: true, chat: ['Gemini: 응'] });
  ok(!rn.input.includes('gemini') && rn.input.includes('AI 캐릭터에게') && rn.input.startsWith('[바로 앞 대화]') && rn.input.endsWith('"안녕"') && rn.questions[0].instructions.startsWith('AI 캐릭터가'), 'gate request: neutral without the name, chat lines first', rn.input);
}
{
  let calls = 0; const inputs = new Set(); const vals = [0.1, 0.2, 0.3, 0.4];
  const gate = async (req) => { const p = vals[calls++ % 4]; inputs.add(req.input); return { ok: true, pPast: p, pGame: 0.1, ps: { past: p } }; };
  const f = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate, call: async () => answer({ recall: [] }) });
  const r = await runOf(f, hostRep([{ host: true, to_me: true, text: '@Gemini 고마워' }]));
  ok(calls === F.GATE.N && r.log.gate_n === F.GATE.N && r.log.gate_got === F.GATE.N && Math.abs(r.log.past - 0.23) < 1e-9 && r.log.past_sd > 0.1 && r.log.need === false, `gate: ${F.GATE.N} calls, the mean (0.23 < 0.5 → no) and spread logged`, JSON.stringify(r.log));
  ok([...inputs][0].includes('AI 캐릭터 gemini에게'), 'gate: the member id in the input by default');
  const logged = JSON.parse(fs.readFileSync(path.join(LOGS, 'front.jsonl'), 'utf8').trim().split('\n').pop());
  ok(logged.gate_n === F.GATE.N && logged.gate_got === F.GATE.N && typeof logged.past_sd === 'number' && typeof logged.game_sd === 'number', 'front.jsonl: n, got, mean, sd');
  calls = 0;
  const f3 = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_GATE_N: '3', MEM_FRONT_PAST_T: '0.15' }, gate, call: async () => answer({ recall: [] }) });
  const r3 = await runOf(f3, hostRep([{ host: true, to_me: true, text: '@Gemini 고마워' }]));
  ok(calls === 3 && r3.log.gate_n === 3 && Math.abs(r3.log.past - 0.2) < 1e-9 && r3.log.need === true && r3.log.why === 'past', 'MEM_FRONT_GATE_N=3 and MEM_FRONT_PAST_T=0.15: 3 calls, mean 0.2 → need', JSON.stringify(r3.log));
  ok(F.createFront({ logsDir: LOGS, env: {}, cfg: { memFrontGateN: 5, memFrontGameT: 0.4, memFrontGateWho: 'neutral' }, readKey: false }).status().gate_n === 5
    && F.createFront({ logsDir: LOGS, env: {}, cfg: { memFrontGameT: 0.4 }, readKey: false }).status().game_t === 0.4
    && F.createFront({ logsDir: LOGS, env: { MEM_FRONT_GATE_N: '999' }, readKey: false }).status().gate_n === F.GATE.N
    && F.createFront({ logsDir: LOGS, env: {}, readKey: false }).status().past_t === 0.5 && F.createFront({ logsDir: LOGS, env: {}, readKey: false }).status().game_t === 0.45, 'settings: config memFrontGateN / memFrontGameT, out of range → default, default thresholds 0.5/0.45');
}
{
  // some calls fail or never answer: the mean of the rest; none: gate error → need
  let i = 0;
  const half = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => (i++ % 2 ? { ok: false, err: 'HTTP 500' } : { ok: true, pPast: 0.8, pGame: 0, ps: { past: 0.8 } }), call: async () => answer({ recall: [] }) });
  const rh = await runOf(half);
  ok(rh.log.gate_got === F.GATE.N / 2 && rh.log.past === 0.8 && rh.log.need && rh.log.gate_err === 'HTTP 500', 'half the calls fail: the mean of the others, the error noted', JSON.stringify(rh.log));
  let j = 0;
  const t0 = Date.now();
  const slow = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_GATE_N: '4' }, gate: () => (j++ < 2 ? Promise.resolve({ ok: true, pPast: 0.1, pGame: 0.1, ps: {} }) : new Promise(() => {})), call: async () => answer({ recall: [] }) });
  const rs = await runOf(slow, hostRep([{ host: true, to_me: true, text: '@Gemini 고마워' }]));
  ok(rs.log.gate_got === 2 && rs.log.need === false && Date.now() - t0 < F.GATE.TIMEOUT_MS + 1500, 'two calls never answer: the batch ends at the time limit with the two back', `${JSON.stringify(rs.log)} ${Date.now() - t0}ms`);
  const dead = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => { throw new Error('net down'); }, call: async () => answer({ recall: [] }) });
  const rd = await runOf(dead);
  ok(rd.log.gate_got === 0 && rd.log.need && rd.log.why === 'gate-error' && /net down/.test(rd.log.gate_err), 'every call throws: gate error → need');
}
{
  // neutral: the members of one host line share one batch; by id each member has its own
  let calls = 0; const gate = async () => { calls++; await new Promise((r) => setTimeout(r, 30)); return { ok: true, pPast: 0.1, pGame: 0.1, ps: {} }; };
  const all = hostRep([{ host: true, to_me: true, text: '@모두 활 모았다' }]);
  const nf = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_GATE_WHO: 'neutral' }, gate, call: async () => answer({ recall: [] }) });
  const [a, b] = await Promise.all(['gemini', 'claude'].map((m, k) => nf.run({ member: m, name: m, world: W, reportId: 20 + k, ctx, report: all, ...side(all) })));
  ok(calls === F.GATE.N && !a.log.gate_shared && b.log.gate_shared === true && a.log.gate_who === 'neutral', `neutral: two members, one batch of ${F.GATE.N} (the second shared)`, `calls ${calls}`);
  calls = 0;
  const idf = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate, call: async () => answer({ recall: [] }) });
  await Promise.all(['gemini', 'claude'].map((m, k) => idf.run({ member: m, name: m, world: W, reportId: 30 + k, ctx, report: all, ...side(all) })));
  ok(calls === 2 * F.GATE.N, 'by id: a batch per member');
  // memFrontGateChat: the chat lines before go into the gate input
  let seenIn = '';
  const cf = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_GATE_CHAT: '2' }, gate: async (req) => { seenIn = req.input; return { ok: true, pPast: 0, pGame: 0, ps: {} }; } });
  const r = await runOf(cf, hostRep([{ who: 'a', text: '하나' }, { who: 'b', text: '둘' }, { who: 'c', text: '셋' }, { host: true, to_me: true, text: '@Gemini 그거 해 줘' }]));
  ok(seenIn.startsWith('[바로 앞 대화]') && seenIn.includes('b: 둘') && seenIn.includes('c: 셋') && !seenIn.includes('a: 하나') && r.log.gate_chat === 2, 'MEM_FRONT_GATE_CHAT=2: the last two lines before the host line in the gate input', seenIn);
}

// ---------------------------------------------------------------- frontfix C: lenient parsing, the raw text logged
{
  const two = '```json\n{"decision":"recall","recall":[{"q":"about","target":"p:Luminous"}],"why":"하나"}\n```\n그리고\n{"recall":[{"q":"game","op":"how","target":"나무 활"}]}';
  const objs = F.allJson(two);
  ok(objs.length === 2 && objs[1].recall[0].target === '나무 활', 'allJson: two objects (fence, text between)');
  const sq = F.splitQueries(objs);
  ok(sq.mq.length === 1 && sq.kq.length === 1, 'splitQueries: the queries of both objects', JSON.stringify(sq));
  const top = F.splitQueries({ decision: 'recall', recall: [{ q: 'when', ago_min: [30, 0] }], game: [{ op: 'how', target: '구리 검' }, { q: 'game', op: 'station', target: '구리 모루' }], memory: [{ q: 'find', text: '버섯' }] });
  ok(top.mq.length === 1 && top.kq.length === 2 && top.kq[0].q === 'game' && top.kq[0].target === '구리 검', 'splitQueries with recall: recall and the game list (an item without q gets q:game); the memory list not read', JSON.stringify(top));
  const noRecall = F.splitQueries({ game: [{ op: 'how', target: '구리 검' }], memory: [{ q: 'find', text: '버섯' }], rejected: [{ q: 'about', target: 'p:Luminous' }] });
  ok(noRecall.mq.length === 1 && noRecall.mq[0].q === 'find' && noRecall.kq.length === 1, 'splitQueries without recall: the game and memory lists, not "rejected"', JSON.stringify(noRecall));
  // review 1 F1: the examples of the review
  const ex1 = F.splitQueries(F.allJson('{"decision":"recall","recall":[{"q":"goal","key":"g:give:CopperSword"}],"why":"건넨 적 확인"}\n참고로 {"q":"about","target":"p:Luminous"}는 쓰지 않았다'));
  ok(ex1.mq.length === 1 && ex1.mq[0].q === 'goal', 'review F1: an example query in the prose after the answer is not a query', JSON.stringify(ex1));
  const ex2 = F.splitQueries(F.allJson('{"decision":"recall","recall":[],"why":"짧은 지시"} (형식 예: {"q":"near","place":"base","radius":32})'));
  ok(ex2 && ex2.mq.length === 0 && ex2.kq.length === 0, 'review F1: recall:[] then a format example → no query (self-filtered)', JSON.stringify(ex2));
  const ex3 = F.splitQueries({ decision: 'recall', recall: [], considered: [{ q: 'about', target: 'p:Luminous' }], rejected: [{ q: 'find', text: 'x' }] });
  ok(ex3 && ex3.mq.length === 0, 'review F1: recall:[] with "considered" / "rejected" lists → no query', JSON.stringify(ex3));
  ok(F.splitQueries({ rejected: [{ q: 'find', text: 'x' }] }) === null, 'review F1: only a "rejected" list → parse failure');
  const sf = await runOf(mk(G(0.9, 0), async () => ({ ok: true, text: '{"decision":"recall","recall":[],"why":"짧은 지시"} (형식 예: {"q":"near","place":"base","radius":32})', ms: 5, err: '' })));
  ok(sf.log.self_filtered === true && sf.block === '', 'review F1: run — the format example does not turn self-filtered into a search');
  const many = F.splitQueries([{ recall: Array.from({ length: 5 }, (_, i) => ({ q: 'find', text: `w${i}` })) }, { recall: [{ q: 'find', text: 'w0' }, ...Array.from({ length: 5 }, (_, i) => ({ q: 'game', op: 'how', target: `t${i}` }))] }]);
  ok(many.mq.length === 3 && many.kq.length === 3 && many.all === 10, 'splitQueries: repeats dropped, MEM_MAX 3 / K_MAX 3 kept', JSON.stringify(many));
  ok(F.splitQueries([{ nope: 1 }, { why: 'x' }]) === null && F.splitQueries({ q: 'find', text: 'x' }).mq.length === 1, 'splitQueries: no recall or list → null; a bare query object counts');
  const raw = '{"decision":"recall","recall":[{"q":"game","op":"uses","target":"분해 및 수리 작업대"}],"why":"' + '가'.repeat(700) + '"}\n{"recall":[{"q":"goal","key":"g:give:CopperHelm"}]}';
  const f = mk(G(0.9, 0), async () => ({ ok: true, text: raw, ms: 5, err: '' }));
  const r = await runOf(f);
  ok(r.log.query_gen_raw?.length === 600 && raw.startsWith(r.log.query_gen_raw) && r.log.query_gen_objects === 2 && r.log.queries.length === 2 && r.log.queries.some((q) => q.key === 'g:give:CopperHelm'), "run: the raw text (600 chars) logged, the second object's query kept", JSON.stringify(r.log.queries));
}

// ---------------------------------------------------------------- frontfix D: the same words again → the earlier decision
{
  let gates = 0, queryCalls = 0, clock = 1_000_000;
  const gate = async () => { gates++; return { ok: true, pPast: 0.9, pGame: 0, ps: { past: 0.9 } }; };
  const call = async () => { queryCalls++; await new Promise((r) => setTimeout(r, 20)); return answer({ recall: [{ q: 'when', ago_min: [60, 0], kind: 'down' }] }); };
  const f = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate, call, now: () => clock });
  const rep = (t) => hostRep([{ host: true, to_me: true, text: t }]);
  const r55 = rep('@Gemini 수리하면 되잖아 왜 새로 만들어?');
  const r1 = await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 55, ctx, report: r55, ...side(r55) });
  clock += 14000;
  const r56 = rep('@Gemini  수리하면 되잖아   왜 새로 만들어??');
  const r2 = await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 56, ctx, report: r56, ...side(r56) });
  ok(gates === F.GATE.N && queryCalls === 1 && r2.log.reuse?.report_id === 55 && r2.log.reuse.ago_ms === 14000 && r2.log.reuse.queries === true, 'the same words 14 s later (spaces, ?? normalized): no new gate or query call, reuse logged', JSON.stringify(r2.log.reuse));
  ok(r2.block && r2.log.query_ms !== undefined && JSON.stringify(r2.log.queries) === JSON.stringify(r1.log.queries), 'reuse: the same queries, the search run again (block made)');
  const r57 = rep('@모두 수리하면 되잖아 왜 새로 만들어?');
  await f.run({ member: 'claude', name: 'Claude', world: W, reportId: 57, ctx, report: r57, ...side(r57) });
  ok(queryCalls === 2, 'another member (or other words): decided anew');
  clock += F.REUSE_MS + 1;
  const r4 = await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 58, ctx, report: r55, ...side(r55) });
  ok(queryCalls === 3 && !r4.log.reuse, `after ${F.REUSE_MS / 1000} s: decided anew`);
  // two at once: the second waits for the first
  const r60 = rep('@Grok 전에 쓰러진 데 어디야?');
  const both = await Promise.all([60, 61].map((id) => f.run({ member: 'grok', name: 'Grok', world: W, reportId: id, ctx, report: r60, ...side(r60) })));
  ok(queryCalls === 4 && both[1].log.reuse?.report_id === 60 && both[1].block, 'the same words while the first is still deciding: one query call, the second reuses it');
  // a failed query call is not kept; a "no" verdict is
  let bad = 0;
  const g2 = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate, call: async () => { bad++; return { ok: false, text: '', ms: 1, err: 'timeout' }; } });
  await runOf(g2); const rb = await runOf(g2);
  ok(bad === 2 && !rb.log.reuse, 'After a failure, repeating the same words retries query generation');
  let ng = 0;
  const g3 = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => { ng++; return { ok: true, pPast: 0.1, pGame: 0.1, ps: {} }; } });
  await runOf(g3, rep('@Gemini 고마워')); const rn = await runOf(g3, rep('@Gemini 고마워'));
  ok(ng === F.GATE.N && rn.log.need === false && rn.log.reuse && rn.block === '', 'a "no" verdict is reused too');
  const g4 = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_REUSE_SEC: '0' }, gate, call });
  const o0 = queryCalls; await runOf(g4); await runOf(g4);
  ok(queryCalls === o0 + 2, 'MEM_FRONT_REUSE_SEC=0: no reuse');
}

// ---------------------------------------------------------------- frontfix E: a line for other members
{
  const M = (t) => JSON.stringify(F.mentions(t));
  ok(M('@Claude 수리하면 되잖아') === '{"ids":["claude"],"all":false}' && F.mentions('@모두 활 들어').all && F.mentions('@all 가자').all && F.mentions('@클로드야 와').ids[0] === 'claude'
    && F.mentions('@allright').ids.length === 0 && !F.mentions('@allright').all && F.mentions('a@claude').ids.length === 0 && F.mentions('@Claudex').ids.length === 0
    && M('@Gemini @그록 둘 다') === '{"ids":["gemini","grok"],"all":false}' && F.mentions('@ChatGPT 좋아').ids[0] === 'gpt', 'mentions: AIMention rules (alias, @모두/@all, Korean particle, word end, e-mail)');
  ok(JSON.stringify(F.namesOthers('@Claude 수리하면 되잖아', 'grok')) === '["claude"]' && F.namesOthers('@Claude 와', 'claude') === null && F.namesOthers('@모두 와', 'grok') === null && F.namesOthers('그냥 말', 'grok') === null && F.namesOthers('@Claude @Grok 와', 'grok') === null, 'namesOthers: only when other members are named and this one is not');
  let gates = 0;
  const f = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => { gates++; return G(0.9, 0.9); }, call: async () => { throw new Error('must not be called'); } });
  const rToClaude = hostRep([{ host: true, text: '@Claude 수리하면 되잖아 왜 새로 만들어?' }]);
  const r = await f.run({ member: 'grok', name: 'Grok', world: W, reportId: 27, ctx, report: rToClaude, ...side(rToClaude) });
  ok(gates === 0 && r.block === '' && r.log.skipped === 'names-other' && JSON.stringify(r.log.to) === '["claude"]', 'a line to Claude reaching grok: no gate, no query call, skipped');
  const logged = JSON.parse(fs.readFileSync(path.join(LOGS, 'front.jsonl'), 'utf8').trim().split('\n').pop());
  ok(logged.skipped === 'names-other' && logged.member === 'grok', 'front.jsonl: the skip and its reason');
  const custom = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, members: { gemini: { name: 'Gem' }, grok: { name: 'Grok' } }, gate: async () => G(0.1, 0.1) });
  const rToGem = hostRep([{ host: true, text: '@Gem 와' }]);
  const rc = await custom.run({ member: 'grok', name: 'Grok', world: W, reportId: 28, ctx, report: rToGem, ...side(rToGem) });
  ok(rc.log.skipped === 'names-other', 'members from the bridge: its names count');
}

// ---------------------------------------------------------------- frontfix review: the words this member got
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
  let gates = 0, queryCalls = 0, turnSeen = '';
  const f = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async (req) => { gates++; return { ok: true, pPast: 0.8, pGame: 0.3, ps: { past: 0.8 }, input: req.input }; }, call: async (s, t) => { queryCalls++; turnSeen = t; return answer({ recall: [{ q: 'find', text: '거대 버섯' }] }); } });
  const r27 = await f.run({ member: 'grok', name: 'Grok', world: W, reportId: 27, ctx, report: rep27, ...side(rep27) });
  ok(!r27.log.skipped && r27.log.utt === BIG && r27.log.need && r27.block && turnSeen.trim().endsWith(BIG), 'grok #27: not skipped, judged and searched on its own words', JSON.stringify({ utt: r27.log.utt, skipped: r27.log.skipped }));
  const r28 = await f.run({ member: 'grok', name: 'Grok', world: W, reportId: 28, ctx, report: rep28, ...side(rep28) });
  ok(gates === F.GATE.N && queryCalls === 1 && r28.log.reuse?.report_id === 27 && r28.log.utt === BIG && r28.block, 'grok #28 (resent): D keyed on the chosen words → the #27 decision reused, the search run again');
  const onlyOther = hostRep(chat.filter((x) => !x.host || x.to === 'Claude'));
  const rs = await f.run({ member: 'grok', name: 'Grok', world: W, reportId: 29, ctx, report: onlyOther, ...side(onlyOther) });
  ok(rs.log.skipped === 'names-other' && queryCalls === 1, 'no host_order and no line to grok or @모두: E skips');
}

// ---------------------------------------------------------------- review 1: F2 order id, F3 to_me, F5 mutants
{
  let gates = 0, queryCalls = 0;
  const gate = async () => { gates++; return { ok: true, pPast: 0.9, pGame: 0, ps: { past: 0.9 } }; };
  const call = async () => { queryCalls++; return answer({ recall: [{ q: 'find', text: '버섯' }] }); };
  const f = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate, call });
  const said = (id, text) => hostRep([{ host: true, to_me: true, text }], { order: { id, text, state: '받음' } });
  const s70 = said(4, '@Gemini 구리 검 하나 만들어서 나한테 줘'), s72 = said(5, '@Gemini 구리 검 하나 만들어서 나한테 줘');
  await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 70, ctx, report: s70, ...side(s70) });
  const again = await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 71, ctx, report: s70, ...side(s70) });
  const anew = await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 72, ctx, report: s72, ...side(s72) });
  ok(again.log.reuse?.report_id === 70 && !anew.log.reuse && queryCalls === 2 && gates === F.GATE.N && anew.log.gate_shared === true, 'F2: the same order id resent → reused; the same words as a new order (new id) → decided anew (generate queries again; the gate batch of the same input within 30 s is shared)', JSON.stringify({ again: again.log.reuse, anew: anew.log.reuse, queryCalls, gates, n: again.log.need, e: anew.log.error }));
  // F3: the game's to_me mark wins over the mention rule
  const toMe = hostRep([{ host: true, text: '@모두 A 해 줘', to_me: true }, { host: true, text: '@모두 B 해 줘', to_me: false }]);
  ok(F.hostUtterance(toMe, 'grok', undefined, side(toMe)) === '@모두 A 해 줘', 'F3: no host_order → the newest line the game marked to_me');
  const noToMe = hostRep([{ host: true, text: '@Grok 와' }, { host: true, text: '@Claude 가' }]);
  ok(F.hostUtterance(noToMe, 'grok', undefined, side(noToMe, 'grok')) === '@Grok 와', 'F3: host line with to_me computed from mention grammar picks @Grok');
}
{
  // F5 M1: two different host lines of one member within SHARE_MS → two batches (the words are in the batch key)
  let calls = 0; const gate = async () => { calls++; return { ok: true, pPast: 0.1, pGame: 0.1, ps: {} }; };
  const f = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate });
  const a = await runOf(f, hostRep([{ host: true, to_me: true, text: '@Gemini 고마워' }]));
  const b = await runOf(f, hostRep([{ host: true, to_me: true, text: '@Gemini 수고했어' }]));
  ok(calls === 2 * F.GATE.N && !a.log.gate_shared && !b.log.gate_shared, 'F5 M1: other words of the same member in the window → their own batch');
  // F5 M13: after SHARE_MS the batch is not shared any more (neutral, two members of one line)
  let clock = 5_000_000; calls = 0;
  const nf = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_GATE_WHO: 'neutral' }, gate, now: () => clock });
  const all = hostRep([{ host: true, to_me: true, text: '@모두 쉬자' }]);
  await nf.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 80, ctx, report: all, ...side(all) });
  clock += F.GATE.SHARE_MS - 1;
  const inWin = await nf.run({ member: 'claude', name: 'Claude', world: W, reportId: 81, ctx, report: all, ...side(all) });
  clock += 2;
  const late = await nf.run({ member: 'grok', name: 'Grok', world: W, reportId: 82, ctx, report: all, ...side(all) });
  ok(inWin.log.gate_shared === true && !late.log.gate_shared && calls === 2 * F.GATE.N, `F5 M13: shared within ${F.GATE.SHARE_MS / 1000} s, a new batch after it`);
  // F5 M14: '@모두 @Claude …' reaches grok too (not skipped)
  let g2 = 0;
  const f2 = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => { g2++; return { ok: true, pPast: 0.1, pGame: 0.1, ps: {} }; } });
  const rAllC = hostRep([{ host: true, text: '@모두 @Claude 보스 가자' }]);
  const r = await f2.run({ member: 'grok', name: 'Grok', world: W, reportId: 83, ctx, report: rAllC, ...side(rAllC) });
  ok(!r.log.skipped && g2 === F.GATE.N && F.namesOthers('@모두 @Claude 보스 가자', 'grok') === null, 'F5 M14: "@모두 @Claude …" is for grok too: judged, not skipped');
}

// ---------------------------------------------------------------- frontfix F: the hand-over check uses g:give:<item>
ok(F.querySystemAll('Gemini').includes('"g:give:CopperSword"') && F.querySystemAll('Gemini').includes('p:호스트'), 'instruction: an earlier hand-over is checked with g:give:<item>, not about p:<host>');

// ---------------------------------------------------------------- B2 (2026-11-15): the front on every upper-LLM call
{
  // the switch: off by default; MEM_FRONT_ALL=0 wins over config; the file turns it off without a restart
  ok(!F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, readKey: false }).allOn(), 'B2: memFrontAll off by default');
  const a1 = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1' }, readKey: false });
  ok(a1.allOn() && !F.createFront({ logsDir: LOGS, env: { MEM_FRONT_ALL: '0' }, cfg: { memFrontAll: true }, readKey: false }).allOn() && F.createFront({ logsDir: LOGS, env: {}, cfg: { memFrontAll: true }, readKey: false }).allOn(), 'B2: MEM_FRONT_ALL=1 / config memFrontAll on, MEM_FRONT_ALL=0 wins');
  fs.writeFileSync(path.join(LOGS, 'mem-front-all.off'), ''); ok(!a1.allOn(), 'B2: mem-front-all.off: off without restart'); fs.rmSync(path.join(LOGS, 'mem-front-all.off'));
  const st = a1.status();
  ok(st.all === true && st.sit_past_t === 0.3 && st.sit_game_t === 0.3 && st.parallel === false && st.fallback === true && st.sit_reuse_s === 60 && st.query_gen_max === 3 && st.query_gen_s === 8 && !('all' in F.createFront({ logsDir: LOGS, env: {}, readKey: false }).status()), 'B2: settings defaults (0.3 / 0.3, sequential, fallback, 60 s, 3 query slots), status unchanged when off', JSON.stringify(st));
  const s2 = F.createFront({ logsDir: LOGS, env: { MEM_FRONT_ALL: '1', MEM_FRONT_SIT_PAST_T: '0.5', MEM_FRONT_PARALLEL: '1', MEM_FRONT_FALLBACK: '0', MEM_FRONT_SIT_REUSE_SEC: '0', MEM_FRONT_QUERY_SEC: '12' }, cfg: { memFrontSitGameT: 0.6 }, readKey: false }).status();
  ok(s2.sit_past_t === 0.5 && s2.sit_game_t === 0.6 && s2.parallel === true && s2.fallback === false && s2.sit_reuse_s === 0 && s2.query_gen_s === 12, 'B2: env / config set the situation settings', JSON.stringify(s2));
  const timeout = (env, cfg) => F.createFront({ env, cfg, readKey: false }).status().query_gen_s;
  ok(timeout({}, { memFrontOpusSec: 11 }) === 11 && timeout({ MEM_FRONT_OPUS_SEC: '12' }, {}) === 12, 'legacy query timeout settings');
  ok(timeout({}, { memFrontQuerySec: 13, memFrontOpusSec: 11 }) === 13 &&
    timeout({ MEM_FRONT_QUERY_SEC: '14', MEM_FRONT_OPUS_SEC: '12' }, { memFrontQuerySec: 13 }) === 14 &&
    timeout({ MEM_FRONT_OPUS_SEC: '12' }, { memFrontQuerySec: 13 }) === 12, 'timeout: environment first, current name first within each source');
  ok(timeout({ MEM_FRONT_QUERY_SEC: '31', MEM_FRONT_OPUS_SEC: '12' }, {}) === 8 && timeout({}, { memFrontQuerySec: 2 }) === 8, 'invalid query timeout uses the default');
}
// 4-zone report shapes for situation path tests
const SR = {
  goal_stalled: {
    wake: { trigger: 'goal_stalled' },
    timeline: [
      { kind: 'my_decision', report: 18, ago_s: 98, what: 'set store CopperAnvil chest:-2,0 → smelt CopperBar …' },
      { kind: 'step_end', ago_s: 0, goal: '자동 가공 넣기 — station:Furnace@0,-3에 CopperBar 15개분', source: 'llm:gemini#18', outcome: 'blocked', basis: '실행기가 막힘으로 끝냄 — 넣기 후보 없음' },
      { kind: 'event', seq: 1, ago_s: 2, text: '일 하나' },
      { kind: 'event', seq: 2, ago_s: 1, text: '일 둘' },
      { kind: 'event', seq: 3, ago_s: 0, text: '일 셋 '.repeat(80) },
    ],
    state: {
      work: {
        goal_now: { text: '없음', by: 'none' },
        plan: { stopped: { at: 'smelt CopperBar 15 station:Furnace@0,-3 mode=put', why: '실행기가 막힘으로 끝냄 — 넣기 후보 없음', left: [] } },
        host_orders: [{ id: 1, text: '@모두 기지를 강화하고 강해지자', ago_s: 791, state: '막힘', active: true }],
        extra: [],
      },
      body: { me: { hp: '116/116', hunger: 34, hand: 'CopperMiningPick', core_dist: 38, tile: '14,35' }, lost_on_down: [] },
      world: {},
    },
    recent: {
      chat: [{ id: 1, who: 'Gemini(나)', is_me: true, text: '화로에 넣을게' }, { id: 2, who: 'Luminous', host: true, text: '@모두 기지를 강화하고 강해지자' }],
      ended: [{ do: 'gather', item: 'CopperOre', count: 15, end: 'completed', got: 15, ago_s: 9 }],
      fights: [],
    },
  },
  back_up: {
    wake: { trigger: 'back_up' },
    timeline: [
      { kind: 'down', id: 1, ago_s: 0, text: '적 SlimeBoss의 공격' },
      { kind: 'event', seq: 1, ago_s: 0, text: '쓰러짐(적 SlimeBoss)' },
    ],
    state: {
      work: { goal_now: { text: '탐험', by: 'me', for_s: 17 }, plan: { step: 3, of: 3, now: 'explore', next: [] } },
      body: { me: { hp: '127/127', hunger: 60, core_dist: 0, tile: '0,0' }, lost_on_down: [{ down: 1, grave: { at: 'tile:-62,11', state: '남아 있음' }, items: { CopperOre: 3 } }] },
      world: {},
    },
    recent: { downs: [{ id: 1, text: '적 SlimeBoss의 공격' }] },
  },
  fight_end: {
    wake: { trigger: 'fight_end' },
    timeline: [{ kind: 'fight', id: 1, ago_s: 2, text: '2초 전 끝, 7초: MushroomBrute. 쓰러진 적 없음.' }],
    state: {
      work: { goal_now: { text: '기지로 돌아가기', by: 'me' }, plan: { step: 1, of: 5, now: 'home', next: ['store PlayerGrave'] } },
      body: { me: { hp: '47/124' } },
      world: {},
    },
    recent: { fights: [{ id: 1, text: '2초 전 끝, 7초: MushroomBrute. 쓰러진 적 없음.' }] },
  },
  gear_worn: {
    wake: { trigger: 'gear_worn' },
    timeline: [{ kind: 'gear_alert', ago_s: 0, text: '곡괭이 CopperMiningPick[슬롯 6, 손] 29% 닳음 — 곧 부서짐(내구도 119/400)' }],
    state: {
      work: { goal_now: { text: '구리 캐기', by: 'me' }, plan: { step: 1, of: 1, now: 'gather CopperOre 20', next: [] } },
      body: { me: { hp: '100/100', hand: 'CopperMiningPick — 닳음' } },
      world: {},
    },
    recent: {},
  },
  periodic: {
    wake: { trigger: 'periodic' },
    timeline: [{ kind: 'event', seq: 1, ago_s: 5, text: '통로 탐색' }],
    state: {
      work: {
        goal_now: { text: '호스트 따라가기', by: 'me' },
        plan: { step: 1, of: 1, now: 'follow', next: [] },
        host_orders: [
          { id: 1, text: '@모두 기지를 강화하고 강해지자', state: '따름' },
          { id: 2, text: '@모두 기지를 강화하고 강해지자', ago_s: 5055, state: '따름', active: true },
        ],
        extra: [{ item: 'Fiber', count: 10, have: 0 }],
      },
      body: { me: { hp: '90/124' } },
      world: {},
    },
    recent: {},
  },
  goal_done: {
    wake: { trigger: 'goal_done' },
    timeline: [{ kind: 'step_end', ago_s: 45, goal: 'WoodenWorkBench을(를) base에 놓기', outcome: 'completed' }],
    state: { work: { goal_now: { text: '없음', by: 'none' }, plan: {} }, body: { me: {} }, world: {} },
    recent: { ended: [{ do: 'place', item: 'WoodenWorkBench', end: 'completed' }] },
  },
};
{
  const t = F.situationText(SR.goal_stalled, 'gemini', side(SR.goal_stalled));
  ok(t.length <= F.SIT.TEXT_MAX && t.startsWith('Core Keeper 게임 속 AI 캐릭터 gemini가 다음 할 일을 정하려 한다.') && t.includes('계기: 목표가 막혔다(goal_stalled).') && t.includes('방금 끝난 목표: 자동 가공 넣기') && t.includes('계획: smelt CopperBar 15') && t.includes('호스트의 가장 최근 지시: @모두 기지를 강화하고 강해지자 (상태 막힘, 791초 전)') && t.includes('체력 116/116') && !t.includes('화로에 넣을게') && !t.includes('일 하나'), 'situationText: ≤ 600, the trigger, goal, plan, host order, the last 2 events, the body; no chat line', t);
  ok(Object.values(SR).every((r) => F.situationText(r, 'gpt', side(r)).length <= F.SIT.TEXT_MAX) && F.situationText({ wake: { trigger: 'x'.repeat(2000) } }, 'gpt').length === F.SIT.TEXT_MAX, 'situationText: never over 600');
  const rq = F.situationRequests('gemini', SR.goal_stalled, 10, side(SR.goal_stalled));
  const order = (q) => q.questions[0].choices.map((c) => c.value).join(',');
  ok(rq.length === 10 && rq.filter((q) => order(q) === 'past,now,routine').length === 5 && rq.filter((q) => order(q) === 'routine,now,past').length === 5 && new Set(rq.map((q) => q.input)).size === 1 && rq[0].questions[1].name === 'game', 'situationRequests: 10 calls, the choices reversed in 5', rq.map(order).join(' '));
  ok(F.verdictSit({ ok: true, pPast: 0.3, pGame: 0 }).why === 'past' && F.verdictSit({ ok: true, pPast: 0.29, pGame: 0.3 }).why === 'game' && !F.verdictSit({ ok: true, pPast: 0.29, pGame: 0.29 }).need && F.verdictSit({ ok: false }).why === 'gate-error', 'verdictSit: 0.3 / 0.3, no word rule, gate error → need');
  const s = F.situationState(SR.goal_stalled, { vitalsFacts: vitalsFrom(SR.goal_stalled), ...side(SR.goal_stalled) });
  ok(s.length <= F.SIT.STATE_MAX && s.includes('계획: smelt CopperBar 15') && s.includes('끝난 까닭:') && s.includes('- 일 하나') && s.includes('#1 @모두') && s.includes('tile:14,35'), 'situationState: plan, step_end detail, the last events, the host order with its id, the tile');
  const sb = F.situationState(SR.back_up, { vitalsFacts: vitalsFrom(SR.back_up), ...side(SR.back_up) });
  ok(sb.includes('남은 무덤: tile:-62,11(1종)') && sb.includes('마지막 쓰러짐: 적 SlimeBoss') && F.situationState(SR.periodic, { vitalsFacts: vitalsFrom(SR.periodic), ...side(SR.periodic) }).includes('열린 호스트 지시: #1') && F.situationState(SR.periodic, { vitalsFacts: vitalsFrom(SR.periodic), ...side(SR.periodic) }).includes('곁목표: Fiber 0/10'), 'situationState: graves, the last down, open orders, extra');
  ok(F.goalKeyOf(goalFrom(SR.goal_stalled)) === 'g:smelt:CopperBar' && F.goalKeyOf(goalFrom(SR.back_up)) === 'g:explore' && F.goalKeyOf(goalFrom(SR.goal_done)) === 'g:place:WoodenWorkBench', 'goalKeyOf: the stopped step, the step now, the last ended');
  const fq = (r, o) => JSON.stringify(F.fallbackQueries(r, { vitalsFacts: vitalsFrom(r), ...side(r), ...o }));
  ok(fq(SR.goal_stalled, { host: 'Luminous' }) === '[{"q":"goal","key":"g:smelt:CopperBar"},{"q":"near","place":"here","radius":24,"show":["chest","station"]}]', 'fallback goal_stalled: goal of the stuck key + near here 24 show chest, station (a stop not about moving; order state 막힘: not open)', fq(SR.goal_stalled, { host: 'Luminous' }));
  const mvRep1 = { ...SR.goal_stalled, state: { ...SR.goal_stalled.state, work: { ...SR.goal_stalled.state.work, plan: {} } }, timeline: [{ kind: 'step_end', ago_s: 0, step: 'gather CopperOre 5', outcome: 'blocked', basis: '이동 실패: 고른 출구가 막힘' }] };
  const mvRep2 = { ...SR.goal_stalled, wake: { trigger: 'plan_step_failed' }, timeline: [], state: { ...SR.goal_stalled.state, work: { ...SR.goal_stalled.state.work, plan: { stopped: { at: 'gather CopperOre 5', why: '경로 없음' } } } } };
  ok(fq(mvRep1, { goalFacts: goalFrom(mvRep1, { last: { do: 'gather', item: 'CopperOre', mode: '', where: '', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: true, items: [] } }) }) === '[{"q":"goal","key":"g:gather:CopperOre"},{"q":"near","place":"here","radius":24,"show":["blocked","dead_end","avoid","down"]}]'
    && fq(mvRep2, { goalFacts: goalFrom(mvRep2, { stopped: { at_do: 'gather', at_item: 'CopperOre', answer_report: 0, move_blocked: true, items: [] } }) }).includes('"show":["blocked","dead_end","avoid","down"]'), 'fallback stop about moving (last.move_blocked or stopped.move_blocked) → near show blocked, dead_end, avoid, down');
  ok(fq(SR.back_up) === '[{"q":"near","place":"here","radius":32,"show":["down","fight","avoid"]},{"q":"when","ago_min":[30,0],"kind":"down"}]', 'fallback back_up: near here 32 (no fell_at) show down, fight, avoid + when down', fq(SR.back_up));
  const fellRep = (fell_at) => ({ ...SR.back_up, state: { ...SR.back_up.state, body: { ...SR.back_up.state.body, lost_on_down: [{ fell_at }] } } });
  ok(fq(fellRep('tile:-61,20')) === '[{"q":"near","place":"tile:-61,20","radius":32,"show":["down","fight","avoid"]},{"q":"when","ago_min":[30,0],"kind":"down"}]', 'fallback back_up: near where it fell (fell_at), not here (the core)', fq(fellRep('tile:-61,20')));
  ok(['-61,20', 'tile:-61.5,20', '(-61,20)', 'cell:-4,1'].every((x) => { const br = fellRep(x); const vf = vitalsFrom(br); return fq(br, { vitalsFacts: vf }).startsWith('[{"q":"near","place":"here","radius":32,') && JSON.stringify(F.codeQueries(br, { game, vitalsFacts: vf, ...side(br) })).startsWith('[{"q":"near","place":"here","radius":24,'); }), 'fallback / code back_up: a fell_at not tile:x,y is not taken (here)');
  ok(fq(SR.fight_end) === '[{"q":"about","target":"MushroomBrute"},{"q":"goal","key":"g:home"}]', 'fallback fight_end: about the enemy', fq(SR.fight_end));
  const gfWorn = gearFacts({ hand: { item: 'CopperMiningPick', slot: 0, wear: 'worn', broken: false, worn: true }, usable_picks: 1, has_damaged_gear: true, alert: { has: true, trigger: 'gear_worn', items: ['CopperMiningPick'] } });
  ok(fq(SR.gear_worn, { gearFacts: gfWorn }) === '[{"q":"goal","key":"g:craft:CopperMiningPick"},{"q":"near","place":"base","radius":32,"show":["station","chest"]},{"q":"game","op":"how","target":"CopperMiningPick"}]', 'fallback gear_worn: goal craft, near base show station, chest, game how', fq(SR.gear_worn, { gearFacts: gfWorn }));
  ok(fq(SR.periodic, { host: 'Luminous' }) === '[{"q":"goal","key":"g:follow"},{"q":"about","target":"p:Luminous"}]' && fq({ wake: { trigger: 'host_said' } }, { host: 'Luminous', speech: true }) === '[{"q":"about","target":"p:Luminous"}]', 'fallback periodic with an open order: goal + about p:<host>; the host\'s words: about p:<host>');
  // one static system for both turns and all members; per-member name, game summary, and known names live in turn
  const sys = F.querySystemAll('Gemini');
  const qpView = F.queryParts(ctx, 'Gemini', 'x');
  ok(['{"q": "find", "text": "막혔던 곳"}', '기지 상자와 그 내용은 {"q": "near", "place": "base", "radius": 32, "show": ["chest"]}', '막힌 출구', '피할 곳', '상자와 그 내용', '들은 말', '{"q": "about", "target": "p:<말한 이>"}', '계획에 넣은 판단', '[지금 상황]', '"g:give:CopperSword"', '[게임 물건 이름] 목록'].every((w) => sys.includes(w)) && !sys.includes('\n\n[본 게임 지식 요약]\n') && !sys.includes('\n\n[게임 물건 이름] 이 캐릭터가 본 범위') && qpView.turn.includes('\n\n캐릭터: Gemini') && qpView.turn.includes('\n\n[본 게임 지식 요약]\n') && qpView.turn.includes('\n\n[게임 물건 이름] 이 캐릭터가 본 범위(이 밖의 것은 아직 모름)\n'), 'querySystemAll: shared static rules only; per-member name and view parts live in turn');
  ok(F.querySystemAll('Gemini') === qpView.system, 'queryParts uses the unified static querySystemAll');
  const sysLines = sys.split('\n');
  const line = (start) => sysLines.find((l) => l.startsWith(start)) || '';
  ok(line('- 플레이어(p:이름이나 캐릭터 이름)의 about은').endsWith('함께 싸움(이어진 싸움은 묶음), 그리고 끝에 들은 말(그 사람이 다른 멤버에게나 모두에게 한 말, 호스트가 그 사람에게 한 말). 캐릭터 이름이나 멤버 id만 써도 된다'), 'querySystemAll (M13): the player about line names its 들은 말 section', line('- 플레이어'));
  ok(line('- {"q": "find", "text": "낱말"}') === '- {"q": "find", "text": "낱말"} — find text: 낱말 → 그 말이 든 기록과 들은 말, 그리고 그 말에 맞는 지금 기억: \'막혔던 곳\'·\'막힘\'(막힌 출구, 최근에 겪은 것부터), \'물\'(가까운 물가), \'밭\', \'피할 곳\', 물건·제작대 이름(든 상자, 기억한 자리)', 'querySystemAll (M22): the find line names the B1 memory it reaches', line('- {"q": "find"'));
  ok(sys.includes('{"q": "when", "ago_min": [분, 분], "kind": "heard"}') && sys.includes('{"q": "follow", "id": "h:…"}') && sys.includes('[들은 말 · …]·[채팅창 알림 · …]'), 'querySystemAll (memall): the final heard query forms (about p:, find, when kind heard, follow h:) and the section heads');
  const { createHash } = await import('node:crypto');
  const SYS_ALL_HASH = process.env.SYS_ALL_HASH_PRINT ? console.log('SYS_ALL', createHash('sha256').update(F.querySystemAll('X')).digest('hex').slice(0, 16)) : 'ab4d1ade01f60dba';
  ok(createHash('sha256').update(F.querySystemAll('X')).digest('hex').slice(0, 16) === SYS_ALL_HASH, 'querySystemAll: the whole text as pinned (its hash)');
  ok(JSON.stringify(F.COUNT_N) === '{"about":20,"near":100,"when":100,"find":30,"goal":10,"follow":10}' && F.SAFE_MAX === 40000 && F.ENTRY_MAX === 1500, 'COUNT_N / SAFE_MAX / ENTRY_MAX defaults (M16)', JSON.stringify(F.COUNT_N));
  const fs1Rep = { ...SR.goal_stalled, wake: { trigger: 'host_said' } };
  ok(F.speechFind('이끼 블록 어디 있어?', game) === '이끼 블록', 'speechFind keeps the shared name in a search for either block');
  const fs1 = F.fallbackQueries(fs1Rep, { host: 'Luminous', speech: true, utt: '@Gemini 구리 주괴 어디 뒀어?', game, ...side(fs1Rep) });
  ok(fs1.some((q) => q.q === 'goal' && q.key === 'g:smelt:CopperBar') && fs1[0].target === 'p:Luminous' && fs1.some((q) => q.q === 'find' && q.text === '구리 주괴'), 'fallback, the host\'s words (M17): about p:<host>, the goal, find of the game name in the words', JSON.stringify(fs1));
  ok(F.speechFind('@Gemini 아까 그 동굴 다시 가자') === '아까' && F.speechFind('@Gemini 어디야?') === '' && F.speechFind('@Gemini 구리 검 만들 수 있어?', game) === '구리 검', 'speechFind: a game name first, else the first content word, never an @name or a common word', [F.speechFind('@Gemini 아까 그 동굴 다시 가자'), F.speechFind('@Gemini 구리 검 만들 수 있어?', game)].join(' / '));
}
{
  // memall (review-B2 중-2 / 하-1 / 하-3): one long entry cut with its ids kept; find's 관찰 and 전에 한 말 counted apart;
  // goal's first attempt kept
  const long = `- 3분 전 "@모두 기지를 강화하자"(Luminous가 실제로 한 말) · 받음→따름→막힘→따름 · 결과: ${Array.from({ length: 150 }, (_, i) => `r:s1.${i} 목표 ${i} 끝`).join('; ')} · 사건 e:11,e:12`;
  const ce = F.capEntry([long], 1500);
  ok(ce.cut > 0 && ce.e.join('\n').length < 1700 && ce.e.join('\n').startsWith('- 3분 전 "@모두') && ce.e.join('\n').endsWith('사건 e:11,e:12') && /그 안의 r:s1\.\d+/.test(ce.e.join('\n')), 'capEntry: a long entry keeps its start, its end (the event ids) and names the ids it cut', ce.e.join('\n').slice(880, 1100));
  const ab = ['(1) {"q":"about","target":"p:Luminous"}', 'p:Luminous: 부탁받은 일 2', '[부탁받은 일 2]', long, '- 9분 전 "짧은 말"'].join('\n');
  const cab = F.capEntries(ab, 'about', 20);
  ok(cab.entry_cut > 0 && cab.text.includes('- 9분 전 "짧은 말"') && cab.text.length < ab.length, 'capEntries: the entry cap acts inside a section the count keeps whole', String(cab.entry_cut));
  ok(F.capEntries(ab, 'about', 20, true, Infinity).text === ab, 'capEntries: entry cap off (Infinity) leaves it');
  const fd = ["(1) {\"q\":\"find\",\"text\":\"구리\"}", "'구리': 관찰 40, 전에 한 말 20", ...Array.from({ length: 40 }, (_, i) => `[e:${500 - i}] 관찰 ${i}`), ...Array.from({ length: 20 }, (_, i) => `[e:${300 - i}] 판단 ${i} (전에 gemini가 한 말, 관찰 아님)`)].join('\n');
  const cfd = F.capEntries(fd, 'find', 30);
  const nObs = (cfd.text.match(/관찰 \d+$/gm) || []).length, nSaid = (cfd.text.match(/판단 \d+/g) || []).length;
  ok(nObs === 20 && nSaid === 10 && cfd.dropped === 30, 'capEntries find (review-B2 하-1): 관찰 20 + 전에 한 말 10 (n/3), each with its own mark', `${nObs} + ${nSaid}, dropped ${cfd.dropped}`);
  const fd2 = ["'x': 관찰 2, 전에 한 말 40", '[e:9] 관찰 a', '[e:8] 관찰 b', ...Array.from({ length: 40 }, (_, i) => `[e:${100 - i}] 판단 ${i}`)].join('\n');
  ok((F.capEntries(fd2, 'find', 30).text.match(/판단 \d+/g) || []).length === 28, 'capEntries find: few observations leave the room to its own words');
  const gl = ['(1) {"q":"goal","key":"g:gather:CopperOre"}', 'g:gather:CopperOre: 시도 14', ...Array.from({ length: 14 }, (_, i) => [`- ${i}분 전 시도 ${i}`, ...(i === 13 ? ['  · 처음 시도의 속'] : [])]).flat()].join('\n');
  const cgl = F.capEntries(gl, 'goal', 10);
  ok(cgl.text.includes('- 13분 전 시도 13\n  · 처음 시도의 속') && cgl.text.includes('시도 9') && !cgl.text.includes('시도 10') && cgl.dropped === 3, 'capEntries goal (review-B2 하-3): the first attempt (the last, with its inside) stays past the cap', cgl.text.split('\n').slice(-4).join(' | '));
}
{
  const rep = { ...R, timeline: [...R.timeline, { kind: 'my_decision', report: 1, ago_s: 10, what: 'set gather TinOre 3', why: '주석 3개 더 캐면 주석 검을 만들 수 있다' }] };
  const seen = [];
  const mkG = (env) => F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_REUSE_SEC: '0', ...env }, gate: async (req) => { seen.push(req.input); return G(0.1, 0); }, call: async () => answer({ recall: [] }) });
  await mkG({}).run({ member: 'gemini', name: 'Gemini', world: W, reportId: 901, ctx, report: rep, ...side(rep) });
  const off = seen.length; await mkG({ MEM_FRONT_GATE_DECISION: '1' }).run({ member: 'gemini', name: 'Gemini', world: W, reportId: 902, ctx, report: rep, ...side(rep) });
  ok(off > 0 && seen.slice(0, off).every((x) => !x.includes('바로 앞 판단')) && seen.slice(off).every((x) => x.endsWith('\ngemini의 바로 앞 판단(목표와 까닭): set gather TinOre 3 — 주석 3개 더 캐면 주석 검을 만들 수 있다')), 'gate decision line: off by default; MEM_FRONT_GATE_DECISION=1 adds the latest decision after the host\'s words', seen.at(-1));
  ok(F.gateRequest({ member: 'gemini', host: 'L', utt: 'u' }).input === F.gateInput('gemini', 'L', 'u') && !('gate_decision' in mkG({}).status()) && mkG({ MEM_FRONT_GATE_DECISION: '1' }).status().gate_decision === true, 'gate decision: no decision → the input byte for byte; status says it only when on');
  // A negative verdict skips query generation. A failed or throwing query call releases its slot.
  let calls = 0;
  const nn = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_NEW: '1', MEM_FRONT_REUSE_SEC: '0' }, gate: async () => G(0.1, 0), call: async () => { calls++; return answer({ recall: [] }); } });
  const r903 = hostRep([{ host: true, to_me: true, text: '@Gemini 안녕' }]);
  await nn.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 903, ctx, report: r903, ...side(r903) });
  ok(calls === 0, 'new path: gate "not needed" → the query model is not called');
  const th = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_NEW: '1', MEM_FRONT_REUSE_SEC: '0' }, gate: async () => G(0.9, 0), call: async () => { throw new Error('boom'); } });
  await th.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 904, ctx, report: R, ...side(R) });
  const tf = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_NEW: '1', MEM_FRONT_REUSE_SEC: '0' }, gate: async () => G(0.9, 0), call: async () => ({ ok: false, text: '', ms: 1, err: 'timeout' }) });
  await tf.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 905, ctx, report: R, ...side(R) });
  ok(th.slots.used === 0 && tf.slots.used === 0, 'new path: after a throwing and a failed query call no slot is held');
}
{
  // review-merge 하-1: goal with exactly n + 1 attempts keeps the first attempt (the last) too
  const g11 = ['g:x: 시도 11', ...Array.from({ length: 11 }, (_, i) => [`- ${i}분 전 시도 ${i}`, ...(i === 10 ? ['  · 처음 시도의 속'] : [])]).flat()].join('\n');
  const c11 = F.capEntries(g11, 'goal', 10);
  ok(c11.dropped === 0 && c11.text === g11, 'capEntries goal (review-merge 하-1): 11 attempts at a cap of 10 — the first attempt stays', c11.text.split('\n').slice(-3).join(' | '));
  const g12 = ['g:x: 시도 12', ...Array.from({ length: 12 }, (_, i) => `- ${i}분 전 시도 ${i}`)].join('\n');
  const c12 = F.capEntries(g12, 'goal', 10);
  ok(c12.dropped === 1 && c12.text.includes('시도 9\n(그 밖 1개는 줄임') && c12.text.endsWith('- 11분 전 시도 11'), 'capEntries goal: 12 at 10 — the first 10, the mark, the first attempt', c12.text.split('\n').slice(-3).join(' | '));
  // review-merge 하-2 and the boundaries (F2 F3 F6): an id is never cut in two; exactly ENTRY_MAX stays whole, one more is cut;
  // the tail keeps its 300 chars or so; the ids named are 12 and the rest counted
  const pad = 'x'.repeat(895);
  const idEntry = [`- ${pad} e:12345 ${Array.from({ length: 30 }, (_, i) => `r:s.${i}`).join(' ')} ${'y'.repeat(700)} · 사건 e:7,e:8`];
  const ci = F.capEntry(idEntry, 1500), ct = ci.e.join('\n');
  ok(ci.cut > 0 && !/\be:12(?!345)\d{0,3}\b …/.test(ct) && !ct.includes(' e:12 …') && ct.includes('그 안의 e:12345,r:s.0') && ct.includes(' 외 19개') && ct.endsWith('· 사건 e:7,e:8'), 'capEntry (review-merge 하-2): the cut never splits an id (e:12345 goes whole into the named ones); 12 ids named, the rest counted', ct.slice(860, 1000));
  const tailLen = ct.length - ct.lastIndexOf(')… ') - 3;
  ok(tailLen >= 280 && tailLen <= 420, 'capEntry: the tail keeps about 300 chars (F6)', String(tailLen));
  const exact = ['- ' + 'z'.repeat(1498)], over = ['- ' + 'z '.repeat(750)];
  ok(F.capEntry(exact, 1500).cut === 0 && F.capEntry(over, 1500).cut > 0, 'capEntry: 1500 chars stay whole, 1501 are cut (F3)', `${exact[0].length} ${over[0].length}`);
  const em = (v) => F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_NEW: '1', MEM_FRONT_ENTRY_MAX: v }, readKey: false }).status().entry_max;
  ok(em('299') === F.ENTRY_MAX && em('300') === 300 && em('off') === 'off' && em('0') === 'off' && em('2500') === 2500, 'MEM_FRONT_ENTRY_MAX: 300 and up as given, under 300 the default, 0 / off none (F4)', [em('299'), em('300'), em('off')].join(' '));
  // review-merge 하-3 (F16): the decision line puts the why first and keeps to 160 chars
  const longPlan = 'set place Torch 6 base → gather Wood 10 → craft WoodenWorkBench 1 → place WoodenWorkBench base → gather CopperOre 20 → smelt CopperBar 10 → craft CopperMiningPick 1';
  const dlRep = { timeline: [{ kind: 'my_decision', report: 1, ago_s: 1, what: longPlan, why: '횃불이 없어 기지가 어둡고 슬라임이 들어온다' }] };
  const dlShortRep = { timeline: [{ kind: 'my_decision', report: 1, ago_s: 1, what: 'keep', why: '짧다' }] };
  const dl = F.decisionLine(goalFrom(dlRep));
  ok(dl.length <= F.GATE_DECISION_MAX && dl.startsWith('횃불이 없어 기지가 어둡고 슬라임이 들어온다 ← set place Torch 6 base') && F.decisionLine(goalFrom(dlShortRep)) === 'keep — 짧다', 'decisionLine (review-merge 하-3): the why first, then the plan, within 160; a short one as it is', dl);
  // F17 F18 F24: MEM_FRONT_GATE_DECISION=0 wins over the config; the .off file turns it off; neutral input names no member
  const gd = (env, cfg = {}) => F.createFront({ cfg, logsDir: LOGS, env: { MEM_FRONT: '1', ...env }, readKey: false }).status().gate_decision === true;
  ok(gd({}, { memFrontGateDecision: true }) && !gd({ MEM_FRONT_GATE_DECISION: '0' }, { memFrontGateDecision: true }) && gd({ MEM_FRONT_GATE_DECISION: '1' }) && !gd({}), 'gate decision switch: config on, MEM_FRONT_GATE_DECISION=0 wins over it, =1 on, default off (F17)');
  fs.writeFileSync(path.join(LOGS, 'mem-front-gate-decision.off'), '');
  ok(!gd({ MEM_FRONT_GATE_DECISION: '1' }), 'gate decision switch: logs/mem-front-gate-decision.off turns it off (F18)');
  fs.rmSync(path.join(LOGS, 'mem-front-gate-decision.off'));
  ok(F.gateRequest({ member: 'gemini', host: 'L', utt: 'u', neutral: true, decision: 'd' }).input.endsWith(`\n${F.NEUTRAL}의 바로 앞 판단(목표와 까닭): d`), 'gate decision: the neutral input names no member (F24)');
}
{
  // review-merge (F20 F23 F15 중-3): the log fields gate_decision and entry_cut in front.jsonl; the fallback through run()
  // takes the host's words (a find of the most complete name); the safety net says what it cut
  const logFile = path.join(LOGS, 'front.jsonl');
  const lastLog = () => JSON.parse(fs.readFileSync(logFile, 'utf8').trim().split('\n').at(-1));
  const rep = { ...R, timeline: [...R.timeline, { kind: 'my_decision', report: 1, ago_s: 5, what: 'gather TinOre 3', why: '주석 검' }] };
  await F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_GATE_DECISION: '1', MEM_FRONT_REUSE_SEC: '0' }, gate: async () => G(0.1, 0), call: async () => answer({ recall: [] }) }).run({ member: 'gemini', name: 'Gemini', world: W, reportId: 950, ctx, report: rep, ...side(rep) });
  ok(lastLog().gate_decision === true, 'front.jsonl: gate_decision when the line went in (F20)');
  const fb = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_NEW: '1', MEM_FRONT_REUSE_SEC: '0' }, gate: async () => G(0.9, 0), call: async () => ({ ok: false, text: '', ms: 1, err: 'timeout' }) });
  const r951 = hostRep([{ host: true, to_me: true, text: '@Gemini 버섯 모자 어디 뒀어?' }]);
  const rf = await fb.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 951, ctx, report: r951, ...side(r951) });
  ok(rf.log.fallback === true && rf.log.queries.some((q) => q.q === 'find' && q.text === '버섯인간 모자') && lastLog().queries.some((q) => q.q === 'find'), 'fallback through run() (F15, review-merge 하-7): the find of the host\'s words, the most complete name', JSON.stringify(rf.log.queries));
  const { context: ctxOf, MemIndex: MI } = await import('../memgraph.mjs');
  const W7 = 'f'.repeat(32), d7 = path.join(T, 'AIPlayers', W7, 'gemini');
  fs.mkdirSync(d7, { recursive: true });
  const longSay = `@Luminous 막혔어 ${'아주 긴 이야기 '.repeat(60)}`;
  fs.writeFileSync(path.join(d7, 'events.jsonl'), [ev(1, 'chat', 50, ['p:Luminous'], { role: 'host', from: 'Luminous', text: '@Gemini 어디 막혔어?' }, null, 'host'), ev(2, 'chat', 60, ['p:Luminous'], { role: 'me', from: 'Gemini', host: 'Luminous', text: longSay }, null, 'llm')].join('\n') + '\n');
  fs.writeFileSync(path.join(d7, 'exp_state.json'), JSON.stringify({ play: 600 }));
  const cl7 = (k, text) => JSON.stringify({ v: 2, id: `s7.${k}`, sess: 's7', seq: k, t: 1 + k, clock: '2026-11-15T15:00:00.000+09:00', play: 100 + k, play_of: 'gpt', plays: { gemini: 100 + k }, world: W7, from_id: 'gpt', from: 'ChatGPT', role: 'member', in_talk: true, to: [], to_names: [], to_all: false, text, tile: [1, 1] });
  fs.writeFileSync(path.join(T, 'AIPlayers', W7, 'chat.jsonl'), Array.from({ length: 30 }, (_, k) => cl7(k + 1, `북쪽 길이 막혔어 ${k}`)).join('\n') + '\n');
  const c7 = () => ctxOf({ root: path.join(T, 'AIPlayers'), world: W7, member: 'gemini', game, index: new MI(d7, game), tile: [0, 0] });
  const host7 = hostRep([{ host: true, to_me: true, text: '@Gemini ChatGPT가 막혔다던 데?' }]);
  const sc = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_NEW: '1', MEM_FRONT_REUSE_SEC: '0', MEM_FRONT_SAFE_MAX: '1000' }, gate: async () => G(0.9, 0), call: async () => answer({ recall: [{ q: 'about', target: 'p:ChatGPT' }, { q: 'find', text: '막혔' }] }) });
  const re = await sc.run({ member: 'gemini', name: 'Gemini', world: W7, reportId: 952, ctx: c7(), report: host7, ...side(host7) });
  ok(re.log.safe_cut === true && re.log.safe_cut_lost?.sections > 0 && lastLog().safe_cut_lost?.sections > 0, 'safety net (review-merge 중-3): front.jsonl says what it cut — old lines and section lines', JSON.stringify(re.log.safe_cut_lost));
  const ecf = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_NEW: '1', MEM_FRONT_REUSE_SEC: '0', MEM_FRONT_ENTRY_MAX: '300' }, gate: async () => G(0.9, 0), call: async () => answer({ recall: [{ q: 'find', text: '막혔' }] }) });
  const r7 = await ecf.run({ member: 'gemini', name: 'Gemini', world: W7, reportId: 953, ctx: c7(), report: host7, ...side(host7) });
  ok(r7.log.entry_cut > 0 && lastLog().entry_cut === r7.log.entry_cut && r7.block.includes('자 줄임'), 'front.jsonl: entry_cut when an entry was cut (F23)', String(r7.log.entry_cut));
}
{
  let gates = 0, queries = 0;
  delete process.env.CELERIS_API_KEY;
  const f = F.createFront({
    readKey: true, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1' },
    gate: async () => { gates++; return G(0, 0); },
    call: async () => { queries++; return answer({ recall: [] }); },
  });
  for (const [mode, report] of [['speech', R], ['situation', SR.goal_stalled]]) {
    const { log } = await runOf(f, report);
    ok(log.mode === mode && log.need === true && log.why === 'no-key' && log.gate_err === undefined && log.self_filtered, `${mode} without Celeris: no gate error, query generation proceeds`);
  }
  ok(gates === 0 && queries === 2, 'without Celeris: no gate calls for speech or situation');
}
{
  // In parallel mode the gate and query model start together.
  // A positive verdict waits for the queries.
  const ev0 = []; let seen = null;
  const gate = async () => { ev0.push('gate-start'); await new Promise((r) => setTimeout(r, 40)); ev0.push('gate-end'); return G(0.6, 0.1); };
  const call = async (sys, turn) => { ev0.push('query-start'); seen = { sys, turn }; await new Promise((r) => setTimeout(r, 60)); return answer({ decision: 'recall', recall: [{ q: 'goal', key: 'g:smelt:CopperBar' }, { q: 'find', text: '막혔던 곳' }], why: '막힌 까닭' }); };
  // In sequential mode a positive verdict triggers query generation.
  const fq0 = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1' }, gate, call });
  const rq0 = await runOf(fq0, SR.goal_stalled);
  ok(ev0.indexOf('query-start') > ev0.lastIndexOf('gate-end') && rq0.block && !rq0.log.parallel && rq0.log.query_gen_wait_ms === undefined, 'situation, default sequential: the gate first, then query generation', ev0.join(' '));
  ev0.length = 0;
  const f = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1', MEM_FRONT_PARALLEL: '1' }, gate, call });
  const r = await runOf(f, SR.goal_stalled);
  ok(ev0.indexOf('query-start') < ev0.indexOf('gate-end') && r.log.query_gen_wait_ms > 0, 'situation parallel (setting on): query generation starts before the gate ends; the front waits for it', ev0.join(' '));
  ok(r.log.mode === 'situation' && r.log.trigger === 'goal_stalled' && r.log.need && r.log.why === 'past' && r.log.parallel === true && r.log.gate_flip === 5 && r.log.queries.length === 2 && !r.log.utt, 'situation log: mode, trigger, verdict, parallel, flips, queries', JSON.stringify({ ...r.log, results: undefined }));
  ok(seen.sys === F.situationParts(ctx, 'Gemini', SR.goal_stalled, { ...side(SR.goal_stalled), vitalsFacts: vitalsFrom(SR.goal_stalled) }).system && seen.turn.startsWith('memory_index') && seen.turn.includes('\n\n[지금 상황]\n계기: 목표가 막혔다') && seen.turn.includes('[바로 앞 대화] 오래된 것부터\nGemini(나): 화로에 넣을게') && seen.turn.endsWith('\n\n계기: 목표가 막혔다. 다음 할 일을 정하기 전에 무엇을 찾아볼지 정한다.'), 'situation turn: the index, [지금 상황], the chat lines, the trigger last', seen.turn.slice(-300));
  ok(r.block.startsWith('[미리 찾은 기억·게임 지식] 지금 상황(계기: 목표가 막혔다)에 맞춰 코드가 먼저 찾아 둔 것이다(질의: ') && r.block.includes('다음 할 일과 관계없으면 쓰지 않는다. 모자라면 recall로 더 찾는다.') && r.block.length <= F.INJECT_MAX && r.log.inject_chars === r.block.length, 'situation block: its own header', r.block.slice(0, 200));
  // one cache: the host's words (all on) and the situation send the same system bytes
  let sp = null;
  const fs1 = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1' }, gate: async () => G(0.9, 0), call: async (s, t) => { sp = { s, t }; return answer({ recall: [{ q: 'find', text: '버섯' }] }); } });
  const rs = await runOf(fs1);
  ok(sp.s === seen.sys && rs.log.sys_hash === r.log.sys_hash && rs.log.mode === 'speech' && rs.log.trigger === 'host_said' && sp.t === F.queryParts(ctx, 'Gemini', '@Gemini 전에 쓰러진 데 어디야?').turn && rs.block.startsWith('[미리 찾은 기억·게임 지식] 호스트의 방금 말에 맞춰 코드가 먼저 찾아 둔 것이다'), 'all on, the host\'s words: the same system as the situation (one cache), the turn and block of before');
}
{
  // a clear "no": the query answer dropped (parallel) / never asked (serial)
  let queryCalls = 0;
  const call = async () => { queryCalls++; await new Promise((r) => setTimeout(r, 30)); return answer({ recall: [{ q: 'find', text: 'x' }] }); };
  const fp = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1', MEM_FRONT_PARALLEL: '1' }, gate: async () => G(0.1, 0.1), call });
  const rp = await runOf(fp, SR.periodic);
  ok(rp.block === '' && rp.log.need === false && rp.log.parallel_drop === true && queryCalls === 1 && rp.log.query_gen_ms === undefined, 'situation "no", parallel setting on: the query answer dropped, no block, its fields not logged');
  await new Promise((r) => setTimeout(r, 60));
  ok(fp.slots.used === 0, 'the dropped query call gives its slot back');
  const fsr = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1' }, gate: async () => G(0.1, 0.1), call });
  const rsr = await runOf(fsr, SR.periodic);
  ok(rsr.block === '' && queryCalls === 1 && !rsr.log.parallel_drop && rsr.log.sys_chars === undefined, 'situation "no", default sequential: no query call');
  const fse = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1' }, gate: async () => ({ ok: false, err: 'timeout', pPast: 1, pGame: 1 }), call });
  const rse = await runOf(fse, SR.periodic);
  ok(rse.block && queryCalls === 2 && rse.log.why === 'gate-error', 'situation gate error, sequential: counted as need, query model called');
  const fsn = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1', MEM_FRONT_PARALLEL: '0' }, gate: async () => G(0.1, 0.5), call });
  const rsn = await runOf(fsn, SR.gear_worn);
  ok(rsn.block && queryCalls === 3 && rsn.log.why === 'game', 'situation need (game), serial: query generation after the gate');
  // Query model returns empty recall: no block (self-filtered)
  const fe = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1' }, gate: async () => G(0.9, 0), call: async () => answer({ recall: [] }) });
  const re = await runOf(fe, SR.periodic);
  ok(re.block === '' && re.log.self_filtered === true && !re.log.fallback, 'situation: query model returns empty recall → no block, no fallback');
}
{
  // If query generation fails, the code supplies default queries.
  const fails = [{ ok: false, text: '', ms: 8000, err: 'timeout' }, { ok: false, text: '', ms: 900, err: 'exit=1 usage limit' }, { ok: true, text: 'no json', ms: 5, err: '' }];
  for (const [i, res] of fails.entries()) {
    const f = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1' }, gate: async () => G(0.9, 0), call: async () => res });
    const r = await runOf(f, SR.goal_stalled);
    ok(r.log.fallback === true && JSON.stringify(r.log.queries) === JSON.stringify(F.fallbackQueries(SR.goal_stalled, { host: ctx.idx.hostName(), ...side(SR.goal_stalled), vitalsFacts: vitalsFrom(SR.goal_stalled) })) && r.block.includes('코드가 고른 기본 검색이다(질의 고르기가 실패해 계기에 따라 정한 질의: ') && !r.log.query_gen_why && r.log.query_gen_err, `fallback after query generation ${['timeout', 'usage limit', 'parse'][i]}: the default queries, the block says so`, JSON.stringify({ q: r.log.queries, e: r.log.query_gen_err }));
  }
  const busy = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1', MEM_FRONT_REUSE_SEC: '0' }, gate: async () => G(0.9, 0), call: async () => ({ ok: false, text: '', ms: 1, err: 'timeout' }) });
  const rh = await runOf(busy);
  ok(rh.log.fallback === true && rh.log.mode === 'speech' && rh.log.queries[0].target === `p:${ctx.idx.hostName()}` && rh.block.startsWith('[미리 찾은 기억·게임 지식] 호스트의 방금 말에 맞춰 코드가 고른 기본 검색이다'), 'all on, the host\'s words, query generation failed: about p:<host> as the default', JSON.stringify(rh.log.queries));
  const nof = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1', MEM_FRONT_FALLBACK: '0' }, gate: async () => G(0.9, 0), call: async () => ({ ok: false, text: '', ms: 1, err: 'timeout' }) });
  const rn = await runOf(nof, SR.back_up);
  ok(rn.block === '' && !rn.log.fallback && rn.log.query_gen_err === 'timeout', 'MEM_FRONT_FALLBACK=0: no default queries');
  const off = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_FALLBACK: '0' }, gate: async () => G(0.9, 0), call: async () => ({ ok: false, text: '', ms: 1, err: 'timeout' }) });
  const ro = await runOf(off);
  let lims = [];
  for (const env of [{ MEM_FRONT: '1' }, { MEM_FRONT: '1', MEM_FRONT_ALL: '1' }, { MEM_FRONT: '1', MEM_FRONT_ALL: '1', MEM_FRONT_QUERY_SEC: '12' }, { MEM_FRONT: '1', MEM_FRONT_QUERY_SEC: '12' }]) {
    await runOf(F.createFront({ logsDir: LOGS, env, gate: async () => G(0.9, 0), call: async (s0, t0, ms) => { lims.push(ms); return answer({ recall: [] }); } }));
  }
  ok(lims[0] > 7900 && lims[0] <= 8000 && lims[1] <= 8000 && lims[2] > 11900 && lims[2] <= 12000 && lims[3] > 11900 && lims[3] <= 12000, 'MEM_FRONT_QUERY_SEC: applies to both speech and situation paths (default 8 s)', lims.join(','));
  ok(ro.block === '' && !ro.log.fallback && ro.log.mode === 'speech', 'MEM_FRONT_FALLBACK=0 (speech): query generation failed → no block');
}
{
  // ③ the same situation again → the earlier queries, the search anew; a retry of it too; another trigger or later: anew
  let queryCalls = 0, clock = 9_000_000;
  const f = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1' }, gate: async () => G(0.9, 0), call: async () => { queryCalls++; return answer({ recall: [{ q: 'goal', key: 'g:smelt:CopperBar' }] }); }, now: () => clock });
  const r1 = await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 90, ctx, report: SR.goal_stalled, ...side(SR.goal_stalled) });
  clock += 20000;
  const r91 = { ...SR.goal_stalled, timeline: [...SR.goal_stalled.timeline.filter((e) => e.kind !== 'event'), { kind: 'event', seq: 9, ago_s: 0, text: '다른 일' }] };
  const r2 = await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 91, ctx, report: r91, ...side(r91) });
  ok(queryCalls === 1 && r2.log.reuse?.report_id === 90 && r2.log.reuse.trigger === 'goal_stalled' && r2.block && JSON.stringify(r2.log.queries) === JSON.stringify(r1.log.queries), 'reuse: the same situation 20 s later → no new query call, the search run again');
  const r92 = { ...SR.goal_stalled, wake: { trigger: 'retry' } };
  const r3 = await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 92, ctx, report: r92, ...side(r92) });
  ok(queryCalls === 1 && r3.log.reuse?.report_id === 90, 'reuse: a retry of the same situation');
  const r93 = { ...SR.goal_stalled, wake: { trigger: 'periodic' } };
  await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 93, ctx, report: r93, ...side(r93) });
  ok(queryCalls === 2, 'another trigger on the same state: decided anew');
  const r94 = { ...SR.goal_stalled, timeline: SR.goal_stalled.timeline.map((e) => (e.kind === 'step_end' ? { ...e, basis: '다른 까닭' } : e)) };
  await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 94, ctx, report: r94, ...side(r94) });
  ok(queryCalls === 3, 'another step_end basis: decided anew');
  clock += F.SIT.REUSE_MS + 1;
  await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 95, ctx, report: SR.goal_stalled, ...side(SR.goal_stalled) });
  ok(queryCalls === 4, `after ${F.SIT.REUSE_MS / 1000} s: decided anew`);
}
{
  // smelt_overlap skipped; a skip line for a situation; QUERY_GEN.MAX_ALL at once
  let n = 0;
  const f = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1' }, gate: async () => { n++; return G(0.9, 0.9); }, call: async () => answer({ recall: [] }) });
  const r = await runOf(f, { ...SR.periodic, wake: { trigger: 'smelt_overlap' } });
  ok(r.block === '' && r.log === null && n === 0, 'smelt_overlap: no front');
  const off = await F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => { n++; return G(0.9, 0.9); } }).run({ member: 'gemini', name: 'Gemini', world: W, reportId: 1, ctx, report: SR.goal_stalled, ...side(SR.goal_stalled) });
  ok(off.log === null && n === 0, 'all off: a situation gets no front (as before)');
  f.skip({ member: 'gemini', world: W, reportId: 96, report: SR.back_up, ...side(SR.back_up), why: 'aborted' });
  const last = JSON.parse(fs.readFileSync(path.join(LOGS, 'front.jsonl'), 'utf8').trim().split('\n').pop());
  ok(last.skipped === 'aborted' && last.mode === 'situation' && last.trigger === 'back_up', 'all on: a skipped situation gets a log line');
  let live = 0, peak = 0;
  const m = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1', MEM_FRONT_REUSE_SEC: '0', MEM_FRONT_SIT_REUSE_SEC: '0' }, gate: async () => G(0.9, 0), call: async () => { live++; peak = Math.max(peak, live); await new Promise((res) => setTimeout(res, 80)); live--; return answer({ recall: [{ q: 'when', ago_min: [10, 0] }] }); } });
  const rs = await Promise.all([1, 2, 3, 4].map((i) => runOf(m, { ...SR.periodic, timeline: [{ kind: 'step_end', ago_s: 0, step: 'follow', outcome: 'blocked', basis: `w${i}` }] })));
  ok(peak === F.QUERY_GEN.MAX_ALL && rs.every((x) => x.log.query_gen_err !== 'busy'), `all on: query calls at once at most ${F.QUERY_GEN.MAX_ALL}, the fourth waits (not busy)`, `peak ${peak}`);
}
{
  // the count cap (user 11-15): entries per section per kind; memgraph's own caps not doubled
  const about = ['(1) {"q":"about","target":"p:Luminous"}', 'p:Luminous …: 부탁받은 일 5 · 나눈 말 12', '[부탁받은 일 5]', ...[1, 2, 3, 4, 5].map((i) => `- ${i}분 전 부탁 ${i}`), '[나눈 말 12]', ...Array.from({ length: 12 }, (_, i) => `- [e:${100 - i}] ${i}분 전 말 ${i}`), '[내가 한 말·판단·문제 보고에 나온 것 9, 최근 5개 — 내가 한 말, 관찰 아님]', ...[1, 2, 3, 4, 5].map((i) => `- [e:${i}] 판단 ${i}`), '(그 밖 4개 — {"q":"find","text":"x"})'].join('\n');
  const ca = F.capEntries(about, 'about', 3);
  ok(ca.dropped === 2 + 9 && ca.sections === 2 && ca.text.includes('- 3분 전 부탁 3') && !ca.text.includes('부탁 4') && ca.text.includes('(그 밖 2개는 줄임 — 더 보려면 recall로 이 질의를 다시)') && ca.text.includes('말 2') && !ca.text.includes('말 3') && ca.text.includes('(그 밖 9개는 줄임') && ca.text.includes('- [e:5] 판단 5') && ca.text.endsWith('(그 밖 4개 — {"q":"find","text":"x"})'), 'capEntries about: the first N per section, "그 밖 K개", the "최근 n개" section (B1b) not counted again', ca.text);
  const when = ['(1) {"q":"when","ago_min":[60,0]}', '60분 전~방금: 사건 6개, 시간순', ...Array.from({ length: 6 }, (_, i) => `[e:${i}] ${60 - i * 10}분 전 일 ${i}`), '(줄 6개 가운데 0개는 종류만 셈)'].join('\n');
  const cw = F.capEntries(when, 'when', 2, false);
  ok(cw.dropped === 4 && cw.text.includes('(앞쪽 그 밖 4개는 줄임)') && !cw.text.includes('일 3') && cw.text.includes('일 4') && cw.text.includes('일 5') && cw.text.indexOf('앞쪽 그 밖') < cw.text.indexOf('일 4') && !cw.text.includes('recall'), 'capEntries when: the newest (last) N, the mark before them; recall off: no recall hint', cw.text);
  const goal = ['(1) {"q":"goal","key":"g:gather:IronOre"}', 'g:gather:IronOre: 시도 3, 최신 먼저', '- 10분 전 시도 a', '  · 싸움 3번', '  · 판단 x', '- 40분 전 시도 b', '  · 싸움 4번', '- 50분 전 시도 c', "[이 목표를 계획에 넣은 판단 9, 최근 3개 — 위 시도의 '· 판단' 말고]", '- [e:1] p1', '- [e:2] p2', '- [e:3] p3', '- (그 밖 6개 — {"q":"find","text":"gather IronOre"})'].join('\n');
  const cg = F.capEntries(goal, 'goal', 1);
  ok(cg.dropped === 1 && cg.text.includes('- 50분 전 시도 c') && cg.text.includes('  · 판단 x') && !cg.text.includes('시도 b') && !cg.text.includes('싸움 4번') && cg.text.includes('- [e:3] p3') && cg.text.includes('- (그 밖 6개'), 'capEntries goal: an attempt keeps its continuation lines, the first attempt stays (memall); the plan-decision section (최근 3개) and memgraph own "그 밖" kept', cg.text);
  const find = ['(1) {"q":"find","text":"막혔던 곳"}', "'막혔던 곳': 관찰 3, 전에 한 말 0", '[지금 기억 — 지난 사건이 아니라 지금 기억하는 것]', '막힌 출구 12곳(…)', ...Array.from({ length: 10 }, (_, i) => `- tile:${i},0에서 북쪽`), '- 외 2곳({"q":"near","place":"tile:x,y"}로 그 둘레)', ...Array.from({ length: 5 }, (_, i) => `[e:${50 - i}] ${i}분 전 막힘 ${i}`)].join('\n');
  const cf = F.capEntries(find, 'find', 2);
  ok(cf.dropped === 3 && cf.text.split('\n').filter((l) => l.startsWith('- tile:')).length === 10 && cf.text.includes('- 외 2곳') && cf.text.includes('막힘 1') && !cf.text.includes('막힘 2'), 'capEntries find: the [지금 기억] lines (B1 caps) not counted, the event lines after them are', cf.text);
  ok(F.capEntries(about, 'game', 1).text === about && F.capEntries(about, 'about', Infinity).text === about && F.capEntries(about, 'about', 100).text === about, 'capEntries: game parts, Infinity and a big N leave the part as it is');
  // aboutdup (2026-11-18): about's attempt lines "[r:…] …" are entries counted with the event lines above them (they were
  // read as section heads and none was counted: 11-15 about o:1001, 65 passed); the B1 sections after them stay apart
  const ar = ['(1) {"q":"about","target":"o:1001"}', 'o:1001 구리 주괴(CopperBar): … 이것을 목표로 한 시도 6', ...Array.from({ length: 3 }, (_, i) => `[e:${90 - i}] ${i}분 전 [r:s.${90 - i}] smelt:CopperBar → 완료`), ...Array.from({ length: 4 }, (_, i) => `[r:s.${10 - i}] store:CopperBar → 완료, 0분, llm`),
    '[내 말 · o:1001 구리 주괴 — 이것이 나온 내가 한 말·판단·문제 보고 7(관찰 아님, 최근 것부터, 5개만 — 더 보려면 …)]', ...Array.from({ length: 5 }, (_, i) => `- [e:${50 - i}] 내 말 ${i}`),
    '[지금 기억 · o:1001 구리 주괴 — 이것이 든 상자 2곳(합 4개, 안을 본 때의 내용, 본 기지(코어)에서 가까운 순)]', '- tile:-2,0 상자에 3개(거리 2, 안을 본 때 22분 전)', '- tile:3,1 상자에 1개(거리 3, 안을 본 때 26분 전)'].join('\n');
  const car = F.capEntries(ar, 'about', 5);
  ok(car.dropped === 2 && car.sections === 1 && car.text.includes('[r:s.9] store') && !car.text.includes('[r:s.8]') && !car.text.includes('[r:s.7]') && car.text.includes('[r:s.9] store:CopperBar → 완료, 0분, llm\n(그 밖 2개는 줄임'), 'capEntries about (aboutdup): the attempt lines count with the event lines (3 + 4 at 5: the first 5, "그 밖 2개")', car.text);
  ok(car.text.split('\n').filter((l) => l.startsWith('- [e:')).length === 5 && car.text.includes('- tile:-2,0 상자에 3개') && car.text.includes('- tile:3,1 상자에 1개'), 'capEntries about (aboutdup): the B1 sections after them are not counted (own words 5, the two chests)', car.text);
  const goalR = ['(1) {"q":"goal","key":"g:smelt:CopperBar"}', 'g:smelt:CopperBar: 시도 2, 최신 먼저', '- 10분 전 [r:s.2] smelt:CopperBar → 완료', '- 20분 전 [r:s.1] smelt:CopperBar → 완료'].join('\n');
  ok(F.capEntries(goalR, 'goal', 10).text === goalR, 'capEntries goal (aboutdup): goal\'s attempt lines ("- … [r:…]") as before');
  // memall: the final B1 / B4 sections (memgraph B1_HEAD) — each its own section, never counted (memgraph caps them), and
  // they never join the old section before them
  const fam = ['(1) {"q":"about","target":"p:ChatGPT"}', 'p:ChatGPT ChatGPT: 나눈 말 25', '[나눈 말 25]', ...Array.from({ length: 25 }, (_, i) => `- [e:${100 - i}] 말 ${i}`),
    '[내 말 · o:1 x — 이것이 나온 내가 한 말·판단·문제 보고 7(관찰 아님, 최근 것부터, 5개만 — 더 보려면 …)]', ...Array.from({ length: 5 }, (_, i) => `- [e:${50 - i}] 내 말 ${i}`),
    '[들은 말 · p:ChatGPT ChatGPT가 한 말·ChatGPT에게 한 말 40(내가 듣기만 한 월드 대화 — 나눈 말·받은 지시 아님, 관찰 아님, 최근 것부터, 10개만 — 더 보려면 …)]', ...Array.from({ length: 10 }, (_, i) => `- [h:s.${i}] 들은 말 ${i}`),
    '[채팅창 알림 · p:ChatGPT ChatGPT가 한 말·ChatGPT에게 한 말 2(게임·모드가 채팅창에 보인 글, 사람의 말 아님, 최근 것부터)]', '- [h:s.n1] 알림 1', '- [h:s.n2] 알림 2'].join('\n');
  const cfam = F.capEntries(fam, 'about', 3);
  ok(cfam.dropped === 22 && cfam.sections === 1 && cfam.text.includes('(그 밖 22개는 줄임') && ['내 말 4', '들은 말 9', '알림 2'].every((x) => cfam.text.includes(x)) && cfam.text.indexOf('(그 밖 22개') < cfam.text.indexOf('[내 말 · '), 'capEntries (memall): 내 말 · 들은 말 · 채팅창 알림 sections kept whole and apart; the old section before them counted alone', cfam.text);
  const plan = ['(1) {"q":"follow","id":"e:2275"}', '[e:2275] 판단 accepted', '[계획 · 이 판단의 계획에 든 목표 14]', ...Array.from({ length: 14 }, (_, i) => `- g:goal${i}`), '[내 말 · 이 말에 나온 것 12]', ...Array.from({ length: 12 }, (_, i) => `- o:${i} 이름`)].join('\n');
  const cpl = F.capEntries(plan, 'follow', F.COUNT_N.follow);
  ok(cpl.dropped === 0 && cpl.text === plan, 'capEntries (memall, review-B1 반영 확인 3): follow\'s 계획 section of 14 goals is not cut at 10', cpl.text);
  const wnd = ['(1) {"q":"when","ago_min":[600,0],"kind":"heard"}', '10분 전~방금: 사건 0개, 시간순', '[들은 말 · 이 구간 50(…, 시간순, 최근 50개만 — 앞쪽 3개는 더 좁은 ago_min)]', ...Array.from({ length: 50 }, (_, i) => `- [h:s.${i}] ${i}`)].join('\n');
  ok(F.capEntries(wnd, 'when', 5).text === wnd, 'capEntries (memall): a when part\'s 들은 말 section (memgraph keeps 50) is not counted again');
  // run, all on: the count cap, no character cut; the safety net only when even that is over
  const many = context({ root: path.join(T, 'AIPlayers'), world: W, member: 'gemini', game, index: new MemIndex(dir, game), tile: null });
  const ans = async () => answer({ recall: [{ q: 'find', text: 'Caveling' }, { q: 'when', ago_min: [600, 0] }] });
  const fc = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1' }, gate: async () => G(0.9, 0), call: ans });
  const rc = await fc.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 120, ctx: many, report: SR.periodic, ...side(SR.periodic) });
  ok(rc.block && rc.log.count_cut > 0 && !rc.log.cut_chars && !rc.log.safe_cut && rc.log.inject_max === F.SAFE_MAX && rc.block.includes('개는 줄임') && !rc.block.includes('자 생략'), 'all on: the count cap cuts entries, no character cut, inject_max = the safety net', JSON.stringify({ c: rc.log.count_cut, s: rc.log.count_sections, cut: rc.log.cut_chars, n: rc.block.length }));
  const fs2 = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1', MEM_FRONT_SAFE_MAX: '2000' }, gate: async () => G(0.9, 0), call: ans });
  const rs2 = await fs2.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 121, ctx: many, report: SR.periodic, ...side(SR.periodic) });
  ok(rs2.block.length <= 2000 && rs2.log.safe_cut === true && rs2.log.cut_chars > 0, 'all on, MEM_FRONT_SAFE_MAX 2000: the safety net cuts and is logged (safe_cut)', JSON.stringify({ n: rs2.block.length, safe: rs2.log.safe_cut }));
  const st = F.createFront({ logsDir: LOGS, env: { MEM_FRONT_ALL: '1', MEM_FRONT_N: 'about:3,when:off,near:x,bogus:4' }, cfg: { memFrontN: { find: 99 } }, readKey: false }).status();
  ok(st.count_n.about === 3 && st.count_n.when === 'off' && st.count_n.near === F.COUNT_N.near && st.count_n.find === F.COUNT_N.find && st.count_n.goal === F.COUNT_N.goal && st.safe_max === F.SAFE_MAX, 'MEM_FRONT_N: per kind (off = none), env over config, a bad value keeps the default', JSON.stringify(st.count_n));
  ok(F.createFront({ logsDir: LOGS, env: { MEM_FRONT_ALL: '1' }, cfg: { memFrontN: { find: 99 }, memFrontSafeMax: 'off' }, readKey: false }).status().count_n.find === 99 && F.createFront({ logsDir: LOGS, env: { MEM_FRONT_ALL: '1' }, cfg: { memFrontSafeMax: 'off' }, readKey: false }).status().safe_max === 'off', 'config memFrontN / memFrontSafeMax');
}
{
  // default speech path: unified system, count cap, safety net, fallback queries, configurable query timeout
  const n1 = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, readKey: false });
  ok(!n1.allOn() && !('all' in n1.status()) && n1.status().count_n.about === F.COUNT_N.about, 'speech path: all off, count_n in status by default');
  let sys = '';
  const fn = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => G(0.9, 0), call: async (s0) => { sys = s0; return answer({ recall: [{ q: 'find', text: 'Caveling' }, { q: 'when', ago_min: [600, 0] }] }); } });
  const many = context({ root: path.join(T, 'AIPlayers'), world: W, member: 'gemini', game, index: new MemIndex(dir, game), tile: null });
  const rn = await fn.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 130, ctx: many, report: R, ...side(R) });
  ok(sys === F.queryParts(many, 'Gemini', 'x').system && rn.log.mode === 'speech' && rn.log.count_cut > 0 && !rn.log.cut_chars && rn.log.inject_max === F.SAFE_MAX, 'speech path: unified system, count cap, safety net', JSON.stringify({ c: rn.log.count_cut, m: rn.log.inject_max }));
  const rs = await fn.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 131, ctx: many, report: SR.goal_stalled, ...side(SR.goal_stalled) });
  ok(rs.log === null && rs.block === '', 'all off: a situation gets no front');
  const ff = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => G(0.9, 0), call: async () => ({ ok: false, text: '', ms: 1, err: 'timeout' }) });
  const rf = await runOf(ff);
  ok(rf.log.fallback === true && rf.block.includes('코드가 고른 기본 검색이다'), 'speech path: query generation failed → the default queries');
  let lim = 0; await runOf(F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_QUERY_SEC: '12' }, gate: async () => G(0.9, 0), call: async (a, b, ms) => { lim = ms; return answer({ recall: [] }); } }));
  ok(lim > 11900, 'speech path: the query timeout setting', String(lim));
}
{
  // memFrontCode uses local queries for non-speech reports and skips both the gate and the query model.
  ok(!F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, readKey: false }).codeOn(), 'memFrontCode: off by default');
  const cs = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_CODE: '1' }, readKey: false });
  ok(cs.codeOn() && !cs.allOn() && cs.status().code === true && JSON.stringify(cs.status().code_triggers) === JSON.stringify(F.CODE_TRIGGERS), 'MEM_FRONT_CODE=1: code on, the triggers in status');
  const cq = (r, gfPatch = null) => {
    const s = side(r);
    if (gfPatch) s.goalFacts = { ...s.goalFacts, ...gfPatch };
    return JSON.stringify(F.codeQueries(r, { game, vitalsFacts: vitalsFrom(r), ...s }));
  };
  ok(cq(SR.goal_stalled) === '[{"q":"goal","key":"g:smelt:CopperBar"}]' && cq(SR.periodic) === '[]' && cq(SR.fight_end) === '[]', 'codeQueries: goal_stalled → the stuck goal; periodic / fight_end: none', cq(SR.goal_stalled));
  ok(cq(SR.goal_stalled, { last: { do: 'smelt', item: 'CopperBar', mode: 'put', where: '', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: true, items: ['CopperOre'] } }) === '[{"q":"goal","key":"g:smelt:CopperBar"},{"q":"about","target":"CopperOre"},{"q":"near","place":"here","radius":16,"show":["blocked","dead_end","avoid","down"]}]', 'codeQueries: structured move_blocked and items → about the item, near here 16 show blocked, dead_end, avoid, down');
  // Structured goal_facts v6 queries (P3R negative, chest approach positive, P5R CookingPot, stopped move_blocked, legacy v5 warning)
  {
    const p3rRep = {
      wake: { trigger: 'plan_step_failed' },
      timeline: [
        { kind: 'step_end', ago_s: 0, step: 'store Wood 7 base', outcome: 'blocked', basis: 'store: Wood 7 넣을 상자 없음 — 기지 상자 모두 가득' },
        { kind: 'event', seq: 1, ago_s: 0, text: 'tidy: 정리할 공용 상자 없음 — Wood 7개는 가방에 둠(내 기억에 있고 길을 아는 기지 상자 없음)' },
      ],
      state: { work: { plan: { stopped: { at: 'store Wood 7 base', why: '붙잡힘', left: [] } } }, body: {}, world: {} },
      recent: {},
    };
    const p3rGf = goalFrom(p3rRep, {
      last: { do: 'store', item: 'Wood', mode: '', where: 'base', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: false, items: [] },
      stopped: { at_do: 'store', at_item: 'Wood', answer_report: 0, move_blocked: false, items: [] },
    });
    const fqP3r = JSON.stringify(F.fallbackQueries(p3rRep, { game, vitalsFacts: vitalsFrom(p3rRep), goalFacts: p3rGf }));
    const cqP3r = JSON.stringify(F.codeQueries(p3rRep, { game, vitalsFacts: vitalsFrom(p3rRep), goalFacts: p3rGf }));
    ok(fqP3r === '[{"q":"goal","key":"g:store:Wood"},{"q":"near","place":"here","radius":24,"show":["chest","station"]}]',
      'fallbackQueries P3R negative: full chest keeps SHOW_STORE', fqP3r);
    ok(cqP3r === '[{"q":"goal","key":"g:store:Wood"}]',
      'codeQueries P3R negative: full chest omits SHOW_MOVE near', cqP3r);

    // Chest approach unreachable positive -> SHOW_MOVE
    const approachGf = goalFrom(p3rRep, {
      last: { do: 'store', item: 'Wood', mode: '', where: 'base', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: true, items: [] },
      stopped: { at_do: 'store', at_item: 'Wood', answer_report: 0, move_blocked: true, items: [] },
    });
    const fqApproach = JSON.stringify(F.fallbackQueries(p3rRep, { game, vitalsFacts: vitalsFrom(p3rRep), goalFacts: approachGf }));
    const cqApproach = JSON.stringify(F.codeQueries(p3rRep, { game, vitalsFacts: vitalsFrom(p3rRep), goalFacts: approachGf }));
    ok(fqApproach === '[{"q":"goal","key":"g:store:Wood"},{"q":"near","place":"here","radius":24,"show":["blocked","dead_end","avoid","down"]}]'
      && cqApproach === '[{"q":"goal","key":"g:store:Wood"},{"q":"near","place":"here","radius":16,"show":["blocked","dead_end","avoid","down"]}]',
      'chest approach blocked positive: selects SHOW_MOVE in fallbackQueries and codeQueries', `${fqApproach} | ${cqApproach}`);

    // P5R cook stall -> CookingPot preserved via o:<numericID> reverse map
    const p5rRep = {
      wake: { trigger: 'goal_stalled' },
      timeline: [
        { kind: 'step_end', ago_s: 0, step: 'cook Mushroom 1', outcome: 'blocked', basis: '넣기 후보 없음 — 솥 CookingPot (7,-7) 9.8칸' },
        { kind: 'event', seq: 1, ago_s: 0, text: 'tidy: 정리할 공용 상자 없음 — WallDirtBlock 41개는 가방에 둠' },
      ],
      state: { work: { plan: { stopped: { at: 'cook Mushroom 1', why: '붙잡힘', left: [] } } }, body: {}, world: {} },
      recent: {},
    };
    const p5rGf = goalFrom(p5rRep, {
      last: { do: 'cook', item: 'Mushroom', mode: 'put', where: '', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: false, items: ['CookingPot', 'NotInGraphItem'] },
      stopped: { at_do: 'cook', at_item: 'Mushroom', answer_report: 0, move_blocked: false, items: ['CookingPot'] },
    });
    const fqP5r = JSON.stringify(F.fallbackQueries(p5rRep, { game, vitalsFacts: vitalsFrom(p5rRep), goalFacts: p5rGf }));
    const cqP5r = JSON.stringify(F.codeQueries(p5rRep, { game, vitalsFacts: vitalsFrom(p5rRep), goalFacts: p5rGf }));
    ok(fqP5r === '[{"q":"goal","key":"g:cook:Mushroom"},{"q":"near","place":"here","radius":24,"show":["chest","station"]}]',
      'fallbackQueries P5R: keeps SHOW_STORE on cook stall', fqP5r);
    ok(cqP5r === '[{"q":"goal","key":"g:cook:Mushroom"},{"q":"about","target":"CookingPot"}]',
      'codeQueries P5R: keeps CookingPot via o:<id> graph reverse map and filters unknown names', cqP5r);

    // Held stopped plan with move_blocked + items
    const moveInStopped = {
      ...SR.goal_stalled,
      timeline: [{ kind: 'step_end', ago_s: 0, step: 'store CopperOre 5', outcome: 'blocked', basis: '실행기가 막힘으로 끝냄' }, { kind: 'event', seq: 1, ago_s: 0, text: '일반 사건' }],
      state: { ...SR.goal_stalled.state, work: { ...SR.goal_stalled.state.work, plan: { stopped: { at: 'store CopperOre 5', why: '붙잡힘', left: [] } } } },
    };
    const moveStoppedGf = goalFrom(moveInStopped, {
      last: { do: 'store', item: 'CopperOre', mode: '', where: '', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: false, items: [] },
      stopped: { at_do: 'store', at_item: 'CopperOre', answer_report: 0, move_blocked: true, items: ['WallDirtBlock'] },
    });
    const fqMove = JSON.stringify(F.fallbackQueries(moveInStopped, { game, vitalsFacts: vitalsFrom(moveInStopped), goalFacts: moveStoppedGf }));
    const cqMove = JSON.stringify(F.codeQueries(moveInStopped, { game, vitalsFacts: vitalsFrom(moveInStopped), goalFacts: moveStoppedGf }));
    ok(fqMove === '[{"q":"goal","key":"g:store:CopperOre"},{"q":"near","place":"here","radius":24,"show":["blocked","dead_end","avoid","down"]}]',
      'fallbackQueries: stopped.move_blocked selects SHOW_MOVE', fqMove);
    ok(cqMove === '[{"q":"goal","key":"g:store:CopperOre"},{"q":"about","target":"WallDirtBlock"},{"q":"near","place":"here","radius":16,"show":["blocked","dead_end","avoid","down"]}]',
      'codeQueries: stopped.move_blocked and stopped.items add about and near SHOW_MOVE', cqMove);

    // Old v5 goal_facts triggers warning and performs zero text fallback
    const legacyV5 = {
      v: 5, now: null,
      last: { do: 'smelt', item: 'CopperBar', mode: 'put', slot: -1, answer_report: 0, ptr_pre: '', ptr_post: '', move_blocked: true, items: ['CopperOre'] },
      stopped: { at_do: 'smelt', at_item: 'CopperBar', answer_report: 0, ptr_pre: '', ptr_post: '', move_blocked: true, items: ['CopperOre'] },
      plan_now: null, recent_first: null, last_decision: null, plan: [], latest_order_id: 0, orders: [],
    };
    const v5Rep = { wake: { trigger: 'goal_stalled' }, timeline: [{ kind: 'step_end', ago_s: 0, step: 'smelt CopperBar 5', outcome: 'blocked', basis: '이동 실패: 길이 막힘 — CopperOre' }], state: { work: { plan: { stopped: { at: 'smelt CopperBar 5', why: '상자 가득', left: [] } } }, body: {}, world: {} }, recent: {} };
    const fqLegacy = JSON.stringify(F.fallbackQueries(v5Rep, { game, goalFacts: legacyV5 }));
    const cqLegacy = JSON.stringify(F.codeQueries(v5Rep, { game, goalFacts: legacyV5 }));
    ok(fqLegacy === '[{"q":"near","place":"here","radius":24,"show":["chest","station"]}]' && cqLegacy === '[]',
      'legacy v5 goal_facts: no fallback to timeline text in fallbackQueries/codeQueries', `${fqLegacy} | ${cqLegacy}`);
  }
  const rep = { wake: { trigger: 'action_replan' }, timeline: [], state: { work: { plan: { step: 1, of: 2, now: 'gather CopperOre 15', next: [] } }, body: { me: { hand: 'CopperMiningPick — 닳음(내구도 81/400, 20%) — 곧 부서짐' } }, world: {} }, recent: {} };
  const gfHand = gearFacts({ hand: { item: 'CopperMiningPick', slot: 0, wear: 'worn', broken: false, worn: true }, usable_picks: 1, has_damaged_gear: true });
  ok(JSON.stringify(F.codeQueries(rep, { game, gearFacts: gfHand, ...side(rep) })) === '[{"q":"goal","key":"g:gather:CopperOre"},{"q":"about","target":"SalvageAndRepairStation"},{"q":"game","op":"how","target":"CopperOre"}]', 'codeQueries action_replan (gold s015 / s036): goal, the repair station for a worn hand, game how of the goal item', JSON.stringify(F.codeQueries(rep, { game, gearFacts: gfHand, ...side(rep) })));
  const backUpDownRep = {
    ...SR.back_up,
    timeline: [{ kind: 'down', id: 1, ago_s: 0, text: '… 적 SlimeBoss의 공격(게임 피해 기록)' }],
    state: { ...SR.back_up.state, body: { ...SR.back_up.state.body, lost_on_down: [{ fell_at: 'tile:-61,20' }] } },
    recent: { downs: [{ id: 1, text: '… 적 SlimeBoss의 공격(게임 피해 기록)' }] },
  };
  ok(cq(backUpDownRep) === '[{"q":"near","place":"tile:-61,20","radius":24,"show":["down","fight","avoid"]},{"q":"about","target":"SlimeBoss"},{"q":"when","ago_min":[30,0],"kind":"down"}]', 'codeQueries back_up: near where it fell show down, fight, avoid, the enemy, the downs (the goal left out at 3)');
  let gates = 0, queryCalls = 0;
  const fc = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_CODE: '1' }, gate: async () => { gates++; return G(0.9, 0.9); }, call: async () => { queryCalls++; return answer({ recall: [] }); } });
  const r1 = await runOf(fc, SR.goal_stalled);
  ok(gates === 0 && queryCalls === 0 && r1.log.mode === 'code' && r1.log.why === 'code' && r1.block.startsWith('[미리 찾은 기억·게임 지식] 지금 상황(계기: 목표가 막혔다)에 맞춰 코드가 계기에 따라 정한 기본 검색이다(질의: '), 'code path: no gate, no query model, the code header', r1.block.slice(0, 120));
  const r2 = await runOf(fc, SR.periodic);
  ok(r2.log === null && r2.block === '' && gates === 0, 'code path: a trigger outside CODE_TRIGGERS gets nothing');
  const r3 = await runOf(fc);
  ok(r3.log.mode === 'speech' && gates === F.GATE.N && queryCalls === 1, 'code path on: the host\'s words still go gate → query generation');
  const both = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_CODE: '1', MEM_FRONT_ALL: '1' }, gate: async () => { gates++; return G(0.9, 0.9); }, call: async () => { queryCalls++; return answer({ recall: [] }); } });
  const r4 = await runOf(both, SR.goal_stalled);
  ok(r4.log.mode === 'situation', 'memFrontAll wins over memFrontCode');
  ok(F.createFront({ logsDir: LOGS, env: { MEM_FRONT_CODE: '1', MEM_FRONT_CODE_TRIGGERS: 'back_up, fight_end' }, readKey: false }).status().code_triggers.join() === 'back_up,fight_end', 'MEM_FRONT_CODE_TRIGGERS');
}
{
  // Default speech-only mode (MEM_FRONT=1 without ALL/CODE): handles host_said only, skips situations, normalized log rows
  const L2 = path.join(T, 'logs-new'); fs.mkdirSync(L2);
  const reports = [
    R,
    hostRep([{ who: 'Gemini(나)', is_me: true, text: '응' }, { host: true, to_me: true, text: '@Gemini 구리 검 만들어 줘' }], { order: { id: 3, text: '@Gemini 구리 검 만들어 줘', state: '받음' } }),
    hostRep([{ host: true, text: '@Claude 와' }]),
    hostRep([{ host: true, to_me: true, text: '@Gemini 고마워' }]),
    ...Object.values(SR),
  ];
  const answers = [answer({ recall: [{ q: 'when', ago_min: [60, 0], kind: 'down' }, { q: 'game', op: 'how', target: '구리 곡괭이' }] }), answer({ recall: [] }), { ok: false, text: '', ms: 1, err: 'timeout' }, { ok: true, text: 'x', ms: 1, err: '' }];
  const sitRuns = [], speechSys = new Set();
  for (const [ai, ans] of answers.entries()) for (const [gi, gv] of [G(0.9, 0), G(0.1, 0.1)].entries()) {
    const f = F.createFront({ logsDir: L2, env: { MEM_FRONT: '1', MEM_FRONT_FALLBACK: '0' }, gate: async (req) => ({ ...gv, input: req.input }), call: async (s) => { speechSys.add(s); return ans; } });
    for (const [k, rep] of reports.entries()) {
      const r = await f.run({ member: 'gemini', name: 'Gemini', world: W, reportId: 100 + k, ctx, report: rep, ...side(rep) });
      if (rep.wake.trigger !== 'host_said') sitRuns.push(r);
      else if (ai >= 2 && gi === 0 && !r.log?.skipped) ok(r.block === '' && !r.log?.fallback, `fallback off: speech error (${ai}) has no fallback block`);
    }
  }
  const rows = fs.readFileSync(path.join(L2, 'front.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
  ok(sitRuns.length > 0 && sitRuns.every((r) => r.block === '' && r.log === null), `all off: non-host_said situations skipped (${sitRuns.length})`);
  ok(speechSys.size === 1 && [...speechSys][0].includes('"show"'), 'speech mode: single unified query system bytes with show');
  ok(rows.length > 20 && rows.every((row) => row.mode === 'speech' && JSON.stringify(normalizeFrontLog(row)) === JSON.stringify(row)), `speech mode: front.jsonl rows normalized with mode speech (${rows.length} lines)`);
}

{
  // B1 / B4 sections are included under count cap
  const { B1_HEAD, runQueries } = await import('../memgraph.mjs');
  const W5 = 'd'.repeat(32), d5 = path.join(T, 'AIPlayers', W5, 'gemini');
  fs.mkdirSync(d5, { recursive: true });
  fs.writeFileSync(path.join(d5, 'events.jsonl'), [ev(1, 'chat', 50, ['p:Luminous'], { role: 'host', from: 'Luminous', text: '@Gemini 어디 막혔어?' }, null, 'host'), ev(2, 'problem', 80, [], { text: '구리 광석 쪽 길이 막혔다' }, null, 'llm')].join('\n') + '\n');
  fs.writeFileSync(path.join(d5, 'exp_state.json'), JSON.stringify({ play: 600 }));
  const cl = (k, text) => JSON.stringify({ v: 2, id: `s5.${k}`, sess: 's5', seq: k, t: 1 + k, clock: '2026-11-15T15:00:00.000+09:00', play: 100 + k, play_of: 'gpt', plays: { gemini: 100 + k }, world: W5, from_id: 'gpt', from: 'ChatGPT', role: 'member', in_talk: true, to: [], to_names: [], to_all: false, text, tile: [1, 1] });
  fs.writeFileSync(path.join(T, 'AIPlayers', W5, 'chat.jsonl'), Array.from({ length: 30 }, (_, k) => cl(k + 1, `북쪽 길이 막혔어 ${k}`)).join('\n') + '\n');
  const c5 = context({ root: path.join(T, 'AIPlayers'), world: W5, member: 'gemini', game, index: new MemIndex(d5, game), tile: [0, 0] });
  const qs5 = [{ q: 'about', target: 'p:ChatGPT' }, { q: 'find', text: '막혔' }];
  const rep5 = hostRep([{ host: true, to_me: true, text: '@Gemini ChatGPT가 막혔다던 데 어디야?' }]);
  const runWith = async (env) => (await F.createFront({ logsDir: LOGS, env, gate: async () => G(0.9, 0), call: async () => answer({ recall: qs5 }) }).run({ member: 'gemini', name: 'Gemini', world: W5, reportId: 500, ctx: c5, report: rep5, ...side(rep5) })).block;
  const on = await runWith({ MEM_FRONT: '1' });
  const secLines = (b) => b.split('\n').filter((l) => B1_HEAD.test(l));
  ok(c5.heard && secLines(runQueries(c5, qs5, { maxQ: 2 }).text).length >= 2, 'memall fixture: the results have 들은 말 sections');
  ok(secLines(on).some((l) => l.startsWith('[들은 말 · p:ChatGPT')) && secLines(on).some((l) => l.startsWith("[들은 말 · '막혔'")) && (on.match(/^- \[h:/gm) || []).length === 25, 'memall: the 들은 말 sections in the block, whole (10 + 15, memgraph\'s caps)', on);
}

// ---------------------------------------------------------------- plan.mjs integration on 4-zone fixture reports
{
  const { createPlan } = await import('../plan.mjs');
  const briefRaw = fs.readFileSync(path.join(BR, 'brief.md'), 'utf8').replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, '$1').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, '');
  const fixture = JSON.parse(fs.readFileSync(path.join(HERE, 'fixtures', 'select-live-20261111.json'), 'utf8'));
  const reps = Object.values(fixture).map((x) => x?.report || x).filter((x) => x && typeof x === 'object' && x.wake?.trigger).slice(0, 6);
  const turnsOf = async (extra, selCfg = { selectBrief: false }, withSide = false) => {
    const turns = [];
    const fake = async (m, brief, turn) => { turns.push(brief + '\n=====\n' + turn); return { ok: true, text: JSON.stringify({ decision: 'hold', for: { report: 1, goal_rev: 1 } }), ms: 1, detail: '' }; };
    const plan = createPlan({ MEMBERS: { gemini: { cli: 'codex', name: 'Gemini' } }, cfg: { aiPlayers: path.join(T, 'AIPlayers'), memoryIndex: true, recall: true, recallBudget: { gemini: 2 }, prefetchTtlMin: 30 }, SEATS: {}, VIA_CLI: {},
      call: fake, FAKE_CHAT: fake,
      adapters: {}, game, briefFor: () => briefRaw.split('{{name}}').join('Gemini'), busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 0 }) },
      log: () => {}, recallLog: () => {}, lat: { gemini: [] }, p90Sec: () => 10, DEADLINE_SEC: 120, selector: createSelector({ game, briefRaw, cfg: selCfg }), ...extra });
    for (const [i, r] of reps.entries()) await plan(makePlanBody({ member: 'gemini', world: W, report_id: i + 1, goal_rev: 1, report: r, vitals_facts: vitalsFrom(r), ...(withSide ? { goal_facts: goalFrom(r), events_facts: eventsFrom(r) } : {}) }), Date.now());
    return turns;
  };
  const none = await turnsOf({});
  const offF = await turnsOf({ front: F.createFront({ logsDir: LOGS, env: {}, gate: async () => { throw new Error('off: never'); }, call: async () => { throw new Error('off: never'); } }) });
  ok(reps.length >= 3 && none.length === reps.length, `plan ran ${reps.length} 4-zone fixture reports`);
  ok(JSON.stringify(offF) === JSON.stringify(none), 'plan with front off = plan without front, byte for byte');
  const noneS = await turnsOf({}, {}), offS = await turnsOf({ front: F.createFront({ logsDir: LOGS, env: {}, gate: async () => { throw new Error('off: never'); }, call: async () => { throw new Error('off: never'); } }) }, {});
  ok(JSON.stringify(offS) === JSON.stringify(noneS) && noneS.every((t) => t.includes('=====\n## 이번 보고에 맞춰 붙인 부분')), 'brief split on: plan with front off = plan without front, byte for byte');
  const noneSide = await turnsOf({}, { selectBrief: false }, true);
  const onF = await turnsOf({ front: F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => G(0.9, 0), call: async () => answer({ recall: [{ q: 'when', ago_min: [60, 0], kind: 'down' }] }) }) }, { selectBrief: false }, true);
  const hs = reps.map((r, i) => r.wake.trigger === 'host_said' ? i : -1).filter((i) => i >= 0);
  ok(hs.length > 0 && hs.every((i) => onF[i].includes('[미리 찾은 기억·게임 지식]')) && reps.every((r, i) => r.wake.trigger === 'host_said' || onF[i] === noneSide[i]), 'front on: the block in host_said turns only, other turns unchanged', `host_said ${hs.length}`);
  const allF = await turnsOf({ front: F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_ALL: '1' }, gate: async () => G(0.9, 0), call: async () => answer({ recall: [{ q: 'when', ago_min: [60, 0], kind: 'down' }] }) }) }, { selectBrief: false }, true);
  ok(reps.every((r, i) => allF[i].includes(r.wake.trigger === 'host_said' ? '[미리 찾은 기억·게임 지식] 호스트의 방금 말에 맞춰' : `[미리 찾은 기억·게임 지식] 지금 상황(계기: ${F.triggerKo(r.wake.trigger)})`)) && reps.some((r) => r.wake.trigger !== 'host_said'), 'plan, all on: a block in every turn, the situation header on the other triggers', reps.map((r) => r.wake.trigger).join(','));
  const chatF = path.join(T, 'AIPlayers', W, 'chat.jsonl');
  const playAtT2 = JSON.parse(fs.readFileSync(path.join(dir, 'events.jsonl'), 'utf8').trim().split('\n').at(-1)).play + 1;
  fs.writeFileSync(chatF, JSON.stringify({ v: 2, id: 'pl.1', sess: 'pl', seq: 1, t: 2, clock: '2026-11-15T15:00:00.000+09:00', play: 40, play_of: 'gpt', plays: { gemini: playAtT2 }, world: W, from_id: 'gpt', from: 'ChatGPT', role: 'member', in_talk: true, to: [], to_names: [], to_all: false, text: '구리 곡괭이 다 만들었어', tile: [1, 1] }) + '\n');
  try {
    linksFollow(true);
    const offC = await turnsOf({ front: F.createFront({ logsDir: LOGS, env: {}, gate: async () => { throw new Error('off: never'); }, call: async () => { throw new Error('off: never'); } }) });
    const onC = await turnsOf({ front: F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1' }, gate: async () => G(0.1, 0), call: async () => answer({ recall: [] }) }) });
    ok(JSON.stringify(offC) === JSON.stringify(none), 'chat.jsonl present, front off — every turn matches without file, byte for byte');
    ok(onC.every((t) => t.includes('\n들은 말\n')) && !offC.some((t) => t.includes('월드 대화에서 듣기만 한 말')), 'front on — the memory_index 들은 말 row in the turns');
  } finally { fs.rmSync(chatF, { force: true }); }
}
{
  // near-선택조회 (2026-11-18): the instruction's hints as JSON (a stop by its reason, a down where it fell, gear); a generated near with show goes into the block as asked and its log names the sections given
  const sys = F.querySystemAll('Gemini');
  ok(['{"q": "near", "place": "here", "radius": 24, "show": ["blocked", "dead_end", "avoid", "down"]}', '{"q": "near", "place": "here", "radius": 24, "show": ["chest", "station"]}', '{"q": "near", "place": "tile:x,y", "radius": 24, "show": ["down", "fight", "avoid"]}', '{"q": "near", "place": "base", "radius": 32, "show": ["station", "chest"]}', '{"q": "near", "place": "base", "radius": 32, "show": ["chest", "station"]} — near place:'].every((w) => sys.includes(w)), 'near show: the hints in JSON in QUERY_SYS_ALL');
  const fr = mk(G(0.9, 0.9), async () => answer({ decision: 'recall', recall: [{ q: 'near', place: 'core', radius: 32, show: ['chest', 'station'] }], why: 'x' }), { MEM_FRONT: '1' });
  const r = await runOf(fr);
  ok(r.block.includes('(1) {"q":"near","place":"core","radius":32,"show":["chest","station"]}\n코어 둘레 32타일: ') && r.block.includes(' · 고른 칸만(show): chest, station — ') && r.log.results?.[0]?.show?.join(',') === 'chest,station', 'near show: a generated near with show → the block as asked, the log results name the sections', `${r.block.slice(0, 400)} ${JSON.stringify(r.log.results)}`);
}
{
  // plan.mjs injects ctx.baseChests from body.stock v2 so front blocks exclude base chests while keeping outside chests
  const { createPlan } = await import('../plan.mjs');
  const Wb = 'f'.repeat(32), dirB = path.join(T, 'AIPlayers', Wb, 'gemini');
  fs.mkdirSync(dirB, { recursive: true });
  fs.writeFileSync(path.join(dirB, 'events.jsonl'), JSON.stringify({ id: 1, sess: 's', t: 1000, play: 100, world: Wb, char: 'gemini', kind: 'session_start', run: null, ents: [], src: 'game', d: {} }) + '\n');
  fs.writeFileSync(path.join(dirB, 'exp_state.json'), JSON.stringify({ play: 600 }));
  fs.writeFileSync(path.join(dirB, 'memory.json'), JSON.stringify({
    baseSet: 1, baseXY: [0, 0],
    chestId: [100, 100], chestXY: [2, -2, 18, 0],
    chestSeen: [1500, 1500], chestPlaced: [1, 0], chestOpened: [1400, 1400],
    chestSlots: [18, 12, 18, 14], chestItems: [0, 1001, 12, 1, 1001, 3],
  }));
  const turns = [];
  const frontInst = F.createFront({ logsDir: LOGS, env: { MEM_FRONT: '1', MEM_FRONT_NEW: '1', MEM_FRONT_ALL: '1' }, gate: async () => G(0.9, 0), call: async () => answer({ recall: [{ q: 'near', place: 'core', radius: 32, show: ['chest', 'station'] }] }) });
  const plan = createPlan({
    MEMBERS: { gemini: { cli: 'codex', name: 'Gemini' } },
    cfg: { aiPlayers: path.join(T, 'AIPlayers'), memoryIndex: false, recall: true, recallBudget: { gemini: 1 }, prefetchTtlMin: 30 },
    call: async (m, brief, turn) => { turns.push(turn); return { ok: true, text: '{"decision":"hold"}', ms: 1, detail: '' }; },
    game, briefFor: () => 'BRIEF', busy: new Set(),
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 0 }) },
    log: () => {}, recallLog: () => {}, lat: { gemini: [] }, p90Sec: () => 10, DEADLINE_SEC: 120, front: frontInst,
  });
  const rep = { wake: { trigger: 'host_said' }, timeline: [], state: { work: { host_orders: [{ id: 1, text: '@Gemini 상자 확인해 줘', state: '받음', active: true }] }, body: { me: { tile: '0,0', hp: '100/100', bag: {} } }, world: {} }, recent: {} };
  const stockV2 = stockFacts({ summed: 2 }, { chests: [
    { key: 'chest:InventoryChest@2,-2', id: 'InventoryChest', x: 2, y: -2, base: 'base' },
    { key: 'chest:InventoryChest@18,0', id: 'InventoryChest', x: 18, y: 0, base: '' },
  ] });
  await plan(makePlanBody({ member: 'gemini', world: Wb, report_id: 1, goal_rev: 1, report: rep, goal_facts: goalFrom(rep), events_facts: eventsFrom(rep), stock: stockV2 }), Date.now());
  await plan(makePlanBody({ member: 'gemini', world: Wb, report_id: 2, goal_rev: 1, report: rep, goal_facts: goalFrom(rep), events_facts: eventsFrom(rep) }), Date.now());
  ok(turns[0].includes('tile:18,0') && !turns[0].includes('tile:2,-2') && turns[0].includes('[기지 상자 1개 — 최신 내용은 이번 보고의 team.base·chests 참고]'),
    'plan.mjs + front: body.stock v2 base chests are excluded from front block while outside chest remains', turns[0]);
  ok(turns[1].includes('tile:2,-2') && turns[1].includes('tile:18,0') && !turns[1].includes('[기지 상자'),
    'plan.mjs + front: without body.stock, base chest filter is inactive', turns[1]);

  // front narrow mode: detailed stock never dumps full base chests on near(show:['chest']) while specific find returns concise match
  const stockDetailed = {
    v: 2,
    scopes: {
      know: { label: '아는 상자 합(남의 몫 포함)', summed: 1, items: { CopperBar: 15 }, unseen: [], noway: [] },
      'base:base': { label: '본 기지 상자 합', summed: 1, stale: false, items: { CopperBar: 15 }, unseen: [], noway: [] },
    },
    base_lines: [{ base: 'base', line: 0, head: '공용 상자 1개(0초 전 읽음 · 남은 칸 10)', tail: '' }],
    base_bounds: [{ id: 'base', x: 0, y: 0, r: 10, boxes: [] }],
    targeted: [],
    outside_lines: [],
    stations: [],
    chests: [
      { key: 'chest:InventoryChest@2,-2', id: 'InventoryChest', x: 2, y: -2, base: 'base', opened: true, free: 10, slots: 18, opened_unix: 1450, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'groups', groups: ['mineral'], tag: '[광물]' }, items: { CopperBar: 15 } },
      { key: 'chest:InventoryChest@18,0', id: 'InventoryChest', x: 18, y: 0, base: '', opened: true, free: 14, slots: 18, opened_unix: 1400, noway: false, from_table: false, table_live: false, table_stale: false, prompt_visible: true },
    ],
  };
  await plan(makePlanBody({ member: 'gemini', world: Wb, report_id: 3, goal_rev: 1, report: rep, goal_facts: goalFrom(rep), events_facts: eventsFrom(rep), stock: stockDetailed }), Date.now());
  ok(turns[2].includes('tile:18,0') && !turns[2].includes('[지금 기억 · 기지 상자 1개') && turns[2].includes('[기지 상자 1개(본 기지 1개)'),
    'plan.mjs + front narrow mode: near(show:chest) emits 1-line summary without dumping full base chest lines', turns[2]);

  // front narrow mode also restricts find and about base-chest hits to concise 1-line summaries
  const frontFindAbout = F.createFront({
    logsDir: LOGS,
    env: { MEM_FRONT: '1', MEM_FRONT_NEW: '1', MEM_FRONT_ALL: '1' },
    gate: async () => G(0.9, 0),
    call: async () => answer({ recall: [{ q: 'find', text: '구리 주괴' }, { q: 'about', target: 'CopperBar' }] }),
  });
  const faTurns = [];
  const planFA = createPlan({
    MEMBERS: { gemini: { cli: 'codex', name: 'Gemini' } },
    cfg: { aiPlayers: path.join(T, 'AIPlayers'), memoryIndex: false, recall: true, recallBudget: { gemini: 1 }, prefetchTtlMin: 30 },
    call: async (m, brief, turn) => { faTurns.push(turn); return { ok: true, text: '{"decision":"hold"}', ms: 1, detail: '' }; },
    game, briefFor: () => 'BRIEF', busy: new Set(),
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 0 }) },
    log: () => {}, recallLog: () => {}, lat: { gemini: [] }, p90Sec: () => 10, DEADLINE_SEC: 120, front: frontFindAbout,
  });
  const repFA = { wake: { trigger: 'host_said' }, timeline: [], state: { work: { host_orders: [{ id: 9, text: '@Gemini 구리 주괴 어디 있어?', state: '받음', active: true }] }, body: { me: { tile: '0,0', hp: '100/100', bag: {} } }, world: {} }, recent: {} };
  await planFA(makePlanBody({ member: 'gemini', world: Wb, report_id: 4, goal_rev: 1, report: repFA, goal_facts: goalFrom(repFA), events_facts: eventsFrom(repFA), stock: stockDetailed }), Date.now());
  ok(faTurns[0].includes('[기지 상자 안 일치 1곳') && faTurns[0].includes('[기지 상자 보유 구리 주괴') && !faTurns[0].includes('chest:상자@2,-2'),
    'plan.mjs + front narrow mode: find and about emit 1-line base chest summaries without dumping individual base chests', faTurns[0]);
}
{
  // K1 (dig-explore): goalKeyOf returns 'g:explore:dig' on goal_facts v6 schema
  const baseGf = goalFacts();
  const stoppedDig = { ...baseGf, stopped: { at_do: 'explore', at_item: '', answer_report: 0, move_blocked: false, items: [] }, last: { do: 'explore', item: '', mode: 'dig', where: '', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: false, items: [] } };
  const stoppedPlain = { ...baseGf, stopped: { at_do: 'explore', at_item: '', answer_report: 0, move_blocked: false, items: [] }, last: { do: 'explore', item: '', mode: '', where: '', outcome: 'blocked', in_timeline: true, slot: -1, answer_report: 0, move_blocked: false, items: [] } };
  const planNowDig = { ...baseGf, plan_now: { do: 'explore', item: '' }, now: { do: 'explore', item: '', count: 0, mode: 'dig', slot: -1 } };
  const planNowPlain = { ...baseGf, plan_now: { do: 'explore', item: '' }, now: { do: 'explore', item: '', count: 0, mode: '', slot: -1 } };
  const standaloneDig = { ...baseGf, now: { do: 'explore', item: '', count: 0, mode: 'dig', slot: -1 }, recent_first: { do: 'gather', item: 'Wood' } };
  const standalonePlain = { ...baseGf, now: { do: 'explore', item: '', count: 0, mode: '', slot: -1 }, recent_first: { do: 'gather', item: 'Wood' } };
  ok(F.goalKeyOf(stoppedDig) === 'g:explore:dig' && F.goalKeyOf(stoppedPlain) === 'g:explore',
    'K1 goalKeyOf: stopped explore uses last.mode (dig -> g:explore:dig, empty -> g:explore)', `${F.goalKeyOf(stoppedDig)} | ${F.goalKeyOf(stoppedPlain)}`);
  ok(F.goalKeyOf(planNowDig) === 'g:explore:dig' && F.goalKeyOf(planNowPlain) === 'g:explore',
    'K1 goalKeyOf: plan_now explore uses now.mode (dig -> g:explore:dig, empty -> g:explore)', `${F.goalKeyOf(planNowDig)} | ${F.goalKeyOf(planNowPlain)}`);
  ok(F.goalKeyOf(standaloneDig) === 'g:explore:dig' && F.goalKeyOf(standalonePlain) === 'g:gather:Wood',
    'K1 goalKeyOf: standalone now explore(dig) returns g:explore:dig; plain now falls through to recent_first', `${F.goalKeyOf(standaloneDig)} | ${F.goalKeyOf(standalonePlain)}`);
}
fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `FAILED ${fails} of ${checks}` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
