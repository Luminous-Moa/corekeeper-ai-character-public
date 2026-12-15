// nsobs-perf.test.mjs — 비발화 근거 관측 on a long record (review-impl R1~R3: the point is 100 h of data, so a long play
// must not turn calls into budget errors). A synthetic character record of NSOBS_PERF_N events (default 300000: about
// 100 h of a busy character) with many connections, orders, plans and blocked takes; a memory.json with many chests and
// stations; three team mates' memory.json. Measures: the index build (memgraph, not ours), the first observe (prep_ms:
// the per-index state built once), then calls after a few appended events (prep_ms and ms must stay small), and the
// team files read again within the reuse window. Writes ~70 MB to a temp folder, removed at the end.
// Run: node test/nsobs-perf.test.mjs   (NSOBS_PERF_N=100000 for a shorter run)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { FileStore, MemIndex } from '../memgraph.mjs';
import { observe } from '../nonspeech-observe.mjs';
import { s015Report, ev, NOW_UNIX } from './nsobs-fixture.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const N = Math.max(10000, +(process.env.NSOBS_PERF_N || 300000));
const NODES = { 'o:4025': { name: 'SalvageAndRepairStation', ko: '분해 및 수리 작업대', alias: ['수리대'] }, 'o:1630': { name: 'CopperBar', ko: '구리 주괴' }, 'o:300': { name: 'Wood', ko: '나무' }, 'o:1001': { name: 'Fiber', ko: '섬유' } };
const game = { nodes: NODES, byName: new Map(Object.entries(NODES).map(([k, n]) => [n.name, k])) };

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'nsobs-perf-'));
const world = path.join(T, 'w'), dir = path.join(world, 'gemini');
fs.mkdirSync(dir, { recursive: true });
// the record: a connection every 20000 events (session_end + session_start, the same sess every other time: a rejoin),
// an order every 50, a plan with a take and its blocked run every 100, fights between
{
  const fd = fs.openSync(path.join(dir, 'events.jsonl'), 'w');
  let buf = [], sess = 'S0', report = 0, run = 0;
  const flush = () => { fs.writeSync(fd, buf.join('\n') + '\n'); buf = []; };
  for (let id = 1; id <= N; id++) {
    const play = id * 1.2, o = { sess, t: NOW_UNIX - (N - id) * 1.2 };
    if (id % 20000 === 1) { buf.push(ev(id, 'session_start', play, {}, o)); report = 0; }
    else if (id % 20000 === 0) { buf.push(ev(id, 'session_end', play, { reason: 'left' }, o)); if ((id / 20000) % 2 === 0) sess = `S${id}`; }
    else if (id % 50 === 0) buf.push(ev(id, 'order', play, { text: `지시 ${id % 400}번 해 줘`, was: '받음', now: id % 150 === 0 ? '끝남' : '따름' }, { ...o, src: 'llm' }));
    else if (id % 100 === 1) { report++; buf.push(ev(id, 'plan_result', play, { result: 'accepted', report, decision: 'set', goal: `take CopperBar 3 chest:${id % 7},${id % 5}` }, { ...o, src: 'llm' })); }
    else if (id % 100 === 2) { run++; buf.push(ev(id, 'goal_end', play, { run: `${sess}.${run}`, sess, key: 'take:CopperBar', kind: 'take', item: 'CopperBar', count: 3, source: 'llm', source_raw: `llm:gemini#${report}`, outcome: id % 300 === 2 ? 'blocked' : 'completed', cls: 'no_place', cause: '실행기 막힘: 기지로 갈 방법이 없음', secs: 2 }, { ...o, run: `${sess}.${run}` })); }
    else buf.push(ev(id, 'fight', play, { secs: 3, enemies: { Slime: 1 }, with: [], downs: 0 }, { ...o, ents: ['enemy:Slime', 'cell:1,1', 'area:Slime'] }));
    if (buf.length >= 5000) flush();
  }
  if (buf.length) flush();
  fs.closeSync(fd);
}
const memOf = (seed) => {
  const chestXY = [], chestOpened = [], chestItems = [], stationId = [], stationXY = [], stationSeen = [], stationPlaced = [];
  for (let i = 0; i < 400; i++) { chestXY.push((i % 40) - 20 + seed, Math.floor(i / 40) - 5); chestOpened.push(NOW_UNIX - i * 10); for (const it of [1630, 300, 1001]) chestItems.push(i, it, (i + it) % 50 + 1); }
  for (let i = 0; i < 200; i++) { stationId.push(i === 7 ? 4025 : 4000 + (i % 30)); stationXY.push(i - 100, seed); stationSeen.push(NOW_UNIX - i); stationPlaced.push(i % 2); }
  return { chestId: chestXY.filter((_, i) => i % 2 === 0).map(() => 100), chestXY, chestOpened, chestItems, stationId, stationXY, stationSeen, stationPlaced, oreId: Array(5000).fill(1), oreXY: Array(10000).fill(3) };
};
fs.writeFileSync(path.join(dir, 'memory.json'), JSON.stringify(memOf(0)));
for (const [i, m] of ['claude', 'gpt', 'grok'].entries()) { fs.mkdirSync(path.join(world, m), { recursive: true }); fs.writeFileSync(path.join(world, m, 'memory.json'), JSON.stringify(memOf(i + 1))); }
const mem = JSON.parse(fs.readFileSync(path.join(dir, 'memory.json'), 'utf8'));

let t = performance.now();
const idx = new MemIndex(dir, null).refresh();
console.log(`  index build (memgraph) ${Math.round(performance.now() - t)} ms, ${idx.ev.length} events`);
const ctx = { dir, store: new FileStore(idx, { mem }), game, play: N * 1.2 };
const report = s015Report({ wake: { trigger: 'periodic' }, state: { work: { plan: { step: 1, of: 2, now: 'take CopperBar 3 chest:1,1', next: ['take Wood 3 chest:2,2'] }, host_orders: [{ id: 1, text: '지시 50번 해 줘', ago_s: 9, state: '따름', active: true }] } } });
const input = () => ({ member: 'gemini', world: 'w', reportId: 9, goalRev: 1, report, sentReport: report, facts: '', index: '', prefetched: '', search: { trees: [], holds: [], lack: ['Fiber'] }, selLog: null, baseTurn: 'x', ctx, nowSec: NOW_UNIX });
const budgetErrors = (L) => L.scenes.flatMap((s) => s.items || []).filter((x) => x.status === 'lookup_error' && x.why === 'budget').length;

const L1 = observe(input(), { budgetMs: 50 });
console.log(`  first call: prep_ms ${L1.prep_ms} (the per-index state, once), ms ${L1.ms}, events ${L1.events}`);
ok(L1.events === N && L1.err === null, `first call fed every event (${L1.events}), no error (${L1.err})`);
ok(budgetErrors(L1) === 0, `first call: no budget error — the state is built outside the budget (ms ${L1.ms})`);
const times = [];
for (let k = 0; k < 20; k++) {
  const base = N + k * 5;
  fs.appendFileSync(path.join(dir, 'events.jsonl'), Array.from({ length: 5 }, (_, j) => ev(base + j + 1, 'fight', (base + j + 1) * 1.2, { secs: 1, enemies: { Slime: 1 }, with: [], downs: 0 }, { sess: 'Slast' })).join('\n') + '\n');
  ctx.store = new FileStore(idx.refresh(), { mem });
  ctx.play = (base + 5) * 1.2;
  const L = observe(input(), { budgetMs: 50 });
  times.push({ prep: L.prep_ms, ms: L.ms, budget: budgetErrors(L) });
}
const worst = (k) => Math.max(...times.map((x) => x[k]));
console.log(`  next 20 calls (5 events appended each): prep_ms max ${worst('prep')}, ms max ${worst('ms')}, median ms ${times.map((x) => x.ms).sort((a, b) => a - b)[10]}`);
ok(worst('prep') < 20, `appended events only: prep_ms stays small (max ${worst('prep')} ms)`);
ok(worst('ms') < 50 && times.every((x) => x.budget === 0), `scenes within the 50 ms budget on a ${N}-event record (max ${worst('ms')} ms), no budget error`);
// team memory.json within the reuse window: no stat, no parse
t = performance.now();
observe(input(), { budgetMs: 50 });
console.log(`  one more call (team files reused): ${Math.round((performance.now() - t) * 10) / 10} ms wall`);
fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
