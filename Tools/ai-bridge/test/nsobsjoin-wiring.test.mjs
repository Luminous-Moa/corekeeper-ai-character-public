// nsobsjoin-wiring.test.mjs — 비발화 근거 관측 (nonspeech-observe.mjs) and 접속 끝 지시 (lastjoin.mjs) together, through the
// real bridge with a fake CLI (합본 nsobsjoin-20261116, 2026-11-16). One character whose last join ended with an open
// instruction closed as 접속끝 (the mod's order close + session_end), then a new join's session_start. A periodic report is
// posted four times with the two switches (mark files) in every pairing:
//   1. both off, 2. observe on, 3. both on, 4. last-join on only.
// Checks: the observe switch never changes the input (1 = 2 bytes, 3 = 4 bytes); the last-join switch off leaves the
// join-end records out of the index, yet the observation reads them back through idx.filtered() (connections by
// session_end, the closed instruction a c1 'prev' item with end session_end, was 따름); with the last-join switch on the
// hint block goes into the turn and the observation finds the instruction there (first_input), the plan log's
// last_join.list naming the same words. Order in plan.mjs: hint block -> baseTurn -> observe -> (after the loop) log, write.
// Needs the game graph (KG_DATA), as nsobs-wiring.test.mjs.
// Run: node test/nsobsjoin-wiring.test.mjs   (port 8397; temp folders only)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import http from 'node:http';
import net from 'node:net';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { findGame } from '../memgraph.mjs';
import { s015Report, ev } from './nsobs-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const KG = process.env.KG_DATA || path.resolve(HERE, '..', '..', 'knowledge', 'data');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

const { game } = findGame(KG);
if (!game) { console.log(`  [FAIL] no game graph in ${KG} (set KG_DATA)`); process.exit(1); }

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'nsobsjoin-wiring-'));
const W = 'd'.repeat(32), AIP = path.join(T, 'AIPlayers'), dir = path.join(AIP, W, 'gemini'), LOGS = path.join(T, 'logs');
fs.mkdirSync(dir, { recursive: true });
fs.mkdirSync(LOGS, { recursive: true });
const NOW = Math.floor(Date.now() / 1000);
const TEXT = '@Gemini 돌 30개 모아 와';
const at = (ago) => ({ t: NOW - ago });
// the last join (sess A): the host's words followed, then the join ended (the mod closes it as 접속끝, then session_end);
// a new game process: session_start of sess B
fs.writeFileSync(path.join(dir, 'events.jsonl'), [
  ev(1, 'session_start', 0, {}, { sess: 'A', ...at(1800) }),
  ev(2, 'order', 10, { text: TEXT, was: '받음', now: '따름', why: '돌부터 캔다', report: 3, trigger: 'host_said', host: 'Luminous' }, { sess: 'A', src: 'llm', ents: ['player:Luminous'], ...at(1790) }),
  ev(3, 'order', 300, { text: TEXT, was: '따름', now: '접속끝', why: '접속이 끝나 지시 목록을 비움(left the hosted game)', report: 3, trigger: 'session_end', host: 'Luminous', id: 1, note: '돌부터 캔다', ago_s: 290, last_report: 4 }, { sess: 'A', ents: ['player:Luminous'], ...at(1500) }),
  ev(4, 'session_end', 300, { reason: 'left the hosted game', last_report: 4, closed: 1, orders: [1] }, { sess: 'A', ...at(1500) }),
  ev(5, 'session_start', 300, {}, { sess: 'B', ...at(120) }),
].join('\n') + '\n');
fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 400 }));
fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: [], heldId: [] }));
fs.writeFileSync(path.join(dir, 'memory.json'), JSON.stringify({ stationId: [], stationXY: [], chestId: [], chestXY: [], chestOpened: [], chestItems: [] }));
const SEEN = path.join(T, 'seen.jsonl');
fs.writeFileSync(path.join(T, 'fake.mjs'), `
import fs from 'node:fs';
export default async function (member, brief, turn, sec) {
  fs.appendFileSync(${JSON.stringify(SEEN)}, JSON.stringify({ member, brief, turn }) + '\\n');
  const rid = +(turn.match(/보고 번호 (\\d+)/) || [])[1];
  return { ok: true, text: JSON.stringify({ decision: 'hold', for: { report: rid, goal_rev: 150 }, why: 'fake' }), ms: 20, detail: '', usage: { input: 1, output: 1 } };
}`);
fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({ aiPlayers: AIP, kgData: KG }));

const PORT = await new Promise((res, rej) => { const s = net.createServer(); s.unref(); s.on('error', rej); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => res(p)); }); });
let child = null, outText = '';
async function start() {
  outText = '';
  child = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], {
    env: { ...process.env, AI_BRIDGE_HOME: T, AI_BRIDGE_PORT: String(PORT), AI_BRIDGE_CONFIG: path.join(T, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), AI_BRIDGE_MEMBERS: 'gemini', AI_BRIDGE_LOGS: LOGS, AI_BRIDGE_NSOBS_FREEZE: '1', MEM_FRONT: '0' },
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  child.stdout.on('data', (d) => (outText += d)); child.stderr.on('data', (d) => (outText += d));
  await new Promise((r) => { const t = setInterval(() => { if (outText.includes('listening')) { clearInterval(t); r(); } }, 50); setTimeout(() => { clearInterval(t); r(); }, 15000); });
  return outText.includes('listening');
}
async function stop() { if (!child) return; const c = child; child = null; c.kill(); await new Promise((r) => c.once('exit', r)); }
function post(body) {
  return new Promise((resolve) => {
    const data = JSON.stringify(body);
    const req = http.request({ host: '127.0.0.1', port: PORT, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json' } }, (res) => {
      let t = ''; res.on('data', (d) => (t += d)); res.on('end', () => resolve({ status: res.statusCode, text: t }));
    });
    req.on('error', () => resolve({ status: 0, text: '' }));
    req.end(data);
  });
}
const readLines = (f) => { try { return fs.readFileSync(f, 'utf8').trim().split('\n').filter(Boolean).map((l) => JSON.parse(l)); } catch { return []; } };
const OBS = path.join(LOGS, 'nonspeech-observe.jsonl'), PLAN = path.join(LOGS, 'plan.jsonl');
// both on by default since 2026-11-17: a call turns a switch off by its .off file (read on every call, no restart)
const MARK_OBS = path.join(LOGS, 'nonspeech-observe.off'), MARK_LJ = path.join(LOGS, 'last-join-orders.off');
const mark = (f, on) => { if (on) fs.rmSync(f, { force: true }); else fs.writeFileSync(f, ''); };
// periodic, no host order in the report: the instruction is only in the memory (and in the hint block while it is on)
const report = () => s015Report({ wake: { trigger: 'periodic' }, state: { work: { host_orders: [] } } });
const prevItem = (l) => l?.scenes?.find((s) => s.scene === 'c')?.items?.find((x) => x.id === 'c1' && x.session === 'prev' && String(x.key || '').includes('돌 30개'));
const HINT = '지난 접속에서 못 끝낸 호스트 지시';

ok(await start(), 'bridge started with the fake CLI', outText.slice(0, 400));
const turns = [];
async function call(rid, obsOn, ljOn) {
  mark(MARK_OBS, obsOn); mark(MARK_LJ, ljOn);
  const r = JSON.parse((await post({ member: 'gemini', world: W, report_id: rid, goal_rev: 150, report: report() })).text);
  ok(r.ok, `#${rid} (observe ${obsOn ? 'on' : 'off'}, last-join ${ljOn ? 'on' : 'off'}): answered (${r.error || ''})`);
  const seen = readLines(SEEN).filter((s) => s.turn.includes(`보고 번호 ${rid},`));
  turns[rid] = seen.at(-1);
  return { plan: readLines(PLAN).filter((l) => l.report_id === rid && l.cli).at(-1), obs: readLines(OBS).filter((l) => l.report_id === rid).at(-1) };
}
// the turn without its report number (the four calls carry 41..44: the number line and the answer's "for")
const bytes = (rid) => turns[rid] ? { brief: turns[rid].brief, turn: turns[rid].turn.split(`보고 번호 ${rid},`).join('보고 번호 N,').split(`{"report": ${rid}, `).join('{"report": N, ') } : null;

const c1 = await call(41, false, false);
const c2 = await call(42, true, false);
const c3 = await call(43, true, true);
const c4 = await call(44, false, true);

// ---- the input: the observe switch never changes it; the last-join switch adds the hint block only
ok(JSON.stringify(bytes(41)) === JSON.stringify(bytes(42)), 'last-join off: observe off / on — the brief and the turn are the same bytes');
ok(JSON.stringify(bytes(43)) === JSON.stringify(bytes(44)), 'last-join on: observe on / off — the brief and the turn are the same bytes');
ok(!bytes(41).turn.includes(HINT) && bytes(43).turn.includes(HINT) && bytes(43).turn.includes(TEXT), 'the hint block only with last-join on, carrying the instruction');
ok(!('last_join' in c1.plan) && !('last_join' in c2.plan), 'last-join off: no last_join field in the plan log');
ok(c3.plan?.last_join?.given === true && c3.plan.last_join.e === 4 && c3.plan.last_join.list?.[0]?.text === TEXT.toLowerCase() && c3.plan.last_join.list[0].was === '따름',
  `last-join on: last_join given, e 4, list [{text, was 따름}] (${JSON.stringify(c3.plan?.last_join)})`);
// ---- the observation: lines only with the observe switch, inputs frozen
ok(!c1.obs && !c4.obs && !!c2.obs && !!c3.obs, 'observe lines only for the two calls with the observe switch on');
ok(c2.obs?.err === null && c3.obs?.err === null && c2.obs?.test_frozen === true, `no observe error, inputs frozen (${c2.obs?.err} / ${c3.obs?.err})`);
// last-join off: the index left the join-end records out of ev; the observation read them back by idx.filtered()
ok(c2.obs?.conn?.by === 'session_end' && c3.obs?.conn?.by === 'session_end' && c2.obs.conn.n === c3.obs.conn.n,
  `connections by session_end either way (filtered() while off) (${JSON.stringify(c2.obs?.conn)} / ${JSON.stringify(c3.obs?.conn)})`);
const p2 = prevItem(c2.obs), p3 = prevItem(c3.obs);
ok(p2?.end === 'session_end' && p2.was === '따름' && p2.status === 'memory_only', `last-join off: the closed instruction is a c1 prev item, end session_end, was 따름, memory_only (${JSON.stringify(p2)})`);
ok(p3?.end === 'session_end' && p3.was === '따름' && p3.status === 'first_input', `last-join on: the same item first_input (the hint block in the prefetched lines) (${JSON.stringify(p3)})`);
// the observation was judged on the turn as sent (after the hint block): its turn hash differs between 2 and 3 only by the block
ok(typeof c2.obs?.turn_hash === 'string' && c2.obs.turn_hash !== c3.obs?.turn_hash, 'the observed turn hash follows the hint block (judged after it)');

await stop();
ok(/last-join orders ON/.test(outText) && /nonspeech observe ON/.test(outText), 'start lines: last-join ON and observe ON (both on by default, no .off file at start)');
if (!process.env.KEEP) fs.rmSync(T, { recursive: true, force: true }); else console.log(T);
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
