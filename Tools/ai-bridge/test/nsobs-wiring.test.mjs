// nsobs-wiring.test.mjs — 비발화 근거 관측 through the real bridge with a fake CLI (design 10절 첫 시험, 6.2 주 보증).
// One s015-shaped report is posted with the switch off, on (mark file, aReportFixed false), and on (config, aReportFixed
// true, after a restart): the brief and the turn the fake CLI got must be the same bytes all three times; only the "on"
// calls write logs/nonspeech-observe.jsonl (report_defect, then memory_only; keys[0].tile -1,-4; orig_report absent;
// sent true; b and c not their cue); plan.jsonl lines keep the same keys. The observe inputs are deep-frozen inside the
// bridge (AI_BRIDGE_NSOBS_FREEZE=1, test only), so a write into them would show as err. With the switch off the bridge
// never loads node:sqlite (no ExperimentalWarning). With AIPlayers/memsql.on the periodic report asks for orders,
// exercising the SQLite lookup with a missing database. Second branch: the station in goal_now.where → first_input at goal_now.where; host_said → no line.
// Needs the game graph (KG_DATA, else this checkout's Tools/knowledge/data), as bridge-wiring.test.mjs.
// Run: node test/nsobs-wiring.test.mjs   (port 8398; temp folders only)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import http from 'node:http';
import net from 'node:net';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { findGame } from '../memgraph.mjs';
import { s015Report, s015Memory, ev } from './nsobs-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const KG = process.env.KG_DATA || path.resolve(HERE, '..', '..', 'knowledge', 'data');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

const { game } = findGame(KG);
if (!game) { console.log(`  [FAIL] no game graph in ${KG} (set KG_DATA)`); process.exit(1); }
const repairKey = game.byName.get('SalvageAndRepairStation');
ok(!!repairKey, `the game graph knows SalvageAndRepairStation (${repairKey})`);
const REPAIR = +String(repairKey).slice(2);

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'nsobs-wiring-'));
const W = 'c'.repeat(32), AIP = path.join(T, 'AIPlayers'), dir = path.join(AIP, W, 'gemini'), LOGS = path.join(T, 'logs');
fs.mkdirSync(dir, { recursive: true });
fs.writeFileSync(path.join(dir, 'events.jsonl'), [ev(1, 'session_start', 0, {}, { sess: 'S' }), ev(2, 'item_first', 50, { item: 'Wood' }, { sess: 'S', ents: ['item:Wood', 'cell:0,0', 'area:Slime'] })].join('\n') + '\n');
fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 1076.9 }));
fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: [REPAIR], heldId: [] }));
fs.writeFileSync(path.join(dir, 'memory.json'), JSON.stringify(s015Memory(REPAIR)));
const SEEN = path.join(T, 'seen.jsonl');
fs.writeFileSync(path.join(T, 'fake.mjs'), `
import fs from 'node:fs';
export default async function (member, brief, turn, sec) {
  fs.appendFileSync(${JSON.stringify(SEEN)}, JSON.stringify({ member, brief, turn }) + '\\n');
  const rid = +(turn.match(/보고 번호 (\\d+)/) || [])[1];
  return { ok: true, text: JSON.stringify({ decision: 'hold', for: { report: rid, goal_rev: 150 }, why: 'fake' }), ms: 20, detail: '', usage: { input: 1, output: 1 } };
}`);
// memsql 기본 켬 (2026-11-25): the bridge's database read pinned off here (this test is the observer's; its own import of node:sqlite
// is what the stderr check below is about), and the mod's database marked off (AIPlayers/memsql.off) until section 5 takes it away
const writeCfg = (extra) => fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({ aiPlayers: AIP, kgData: KG, memSqlRead: 'off', ...extra }));
fs.mkdirSync(AIP, { recursive: true }); fs.writeFileSync(path.join(AIP, 'memsql.off'), '');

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
const body = (report, rid = 25) => ({ member: 'gemini', world: W, report_id: rid, goal_rev: 150, report });
const readLines = (f) => { try { return fs.readFileSync(f, 'utf8').trim().split('\n').filter(Boolean).map((l) => JSON.parse(l)); } catch { return []; } };
const OBS = path.join(LOGS, 'nonspeech-observe.jsonl');
const a3Of = (l) => l?.scenes?.find((s) => s.scene === 'a')?.items?.find((x) => x.id === 'a3');

// Start with no marks, then enable observation without restarting.
writeCfg({});
fs.mkdirSync(LOGS, { recursive: true });
ok(await start(), 'bridge started with the fake CLI', outText.slice(0, 400));
ok(!/nonspeech observe/.test(outText), 'off by default: no observation start line');
const r1 = JSON.parse((await post(body(s015Report()))).text);
ok(r1.ok && r1.answer?.decision === 'hold', `off: answered (${r1.error || ''})`);
ok(!fs.existsSync(OBS), 'off: no nonspeech-observe.jsonl line');
fs.writeFileSync(path.join(LOGS, 'nonspeech-observe.on'), '');
const r2 = JSON.parse((await post(body(s015Report()))).text);
ok(r2.ok, 'on (.on file created, no restart): answered');
let obs = readLines(OBS);
ok(obs.length === 1 && obs[0].err === null, `on: one line, no error (inputs frozen in the bridge) (${obs[0]?.err})`, JSON.stringify(obs[0])?.slice(0, 300));
ok(obs[0]?.test_frozen === true, 'the observe inputs were really frozen (review R10)');
ok(typeof obs[0]?.t_end === 'string' && obs[0].t_end >= obs[0].t, 't_end written after the loop (review F6)');
ok(a3Of(obs[0])?.status === 'report_defect' && obs[0].a_report_rule === 'pre_fix', `aReportFixed false: a3 report_defect (${a3Of(obs[0])?.status})`);
ok(a3Of(obs[0])?.keys?.[0]?.tile?.join() === '-1,-4' && a3Of(obs[0]).orig_report === 'absent' && obs[0].sent === true, 'keys[0].tile -1,-4, orig_report absent, sent true');
ok(obs[0].scenes.find((s) => s.scene === 'b')?.cue === null && obs[0].scenes.find((s) => s.scene === 'c')?.cue === null, 'b and c: cue null');
ok(obs[0].select?.cut === true && typeof obs[0].turn_hash === 'string' && obs[0].sent_chars > 0 && obs[0].db === null, 'the line has select, turn_hash, sent_chars; no db with memsql.off');
// host_said: no line
await post(body(s015Report({ wake: { trigger: 'host_said' } }), 26));
ok(readLines(OBS).length === 1, 'host_said: not observed (no line)');
fs.writeFileSync(path.join(LOGS, 'nonspeech-observe.off'), '');
const blocked = JSON.parse((await post(body(s015Report(), 29))).text);
ok(blocked.ok && readLines(OBS).length === 1, 'the off mark overrides the on mark without restarting');
fs.rmSync(path.join(LOGS, 'nonspeech-observe.on'));
fs.rmSync(path.join(LOGS, 'nonspeech-observe.off'));
const out1 = outText;
await stop();

// ---- 2. enabled by config, aReportFixed true, after a restart
writeCfg({ nonSpeechObserve: { on: true, aReportFixed: true } });
ok(await start(), 'bridge restarted with observation enabled in config');
ok(/nonspeech observe ON/.test(outText), 'config on:true: the start line says ON', (outText.match(/.*nonspeech observe.*/) || [''])[0]);
// r5fix (R5 live D3): the start line names the memory database by the new default — off here (AIPlayers/memsql.off), never "memsql.on"
ok(/memory database off \(AIPlayers\/memsql\.off found: files only\)/.test(outText) && !/memsql\.on/.test(outText), 'the start line: memory database off (AIPlayers/memsql.off found), no memsql.on', (outText.match(/.*nonspeech observe.*/) || [''])[0]);
const r3 = JSON.parse((await post(body(s015Report()))).text);
ok(r3.ok, 'on (config): answered');
obs = readLines(OBS);
ok(obs.length === 2 && a3Of(obs[1])?.status === 'memory_only' && obs[1].a_report_rule === 'post_fix' && a3Of(obs[1]).keys[0]?.tile?.join() === '-1,-4' && obs[1].sent === true, `aReportFixed true: a3 memory_only (${a3Of(obs[1])?.status})`);
// ---- 3. the bytes: the three calls of the same report sent the same brief and turn
{
  const seen = readLines(SEEN).filter((s) => /보고 번호 25,/.test(s.turn));
  ok(seen.length === 3, `three calls of report 25 reached the fake CLI (${seen.length})`);
  ok(seen.length === 3 && seen[1].brief === seen[0].brief && seen[2].brief === seen[0].brief, 'off / on / on: the brief is the same bytes');
  ok(seen.length === 3 && seen[1].turn === seen[0].turn && seen[2].turn === seen[0].turn, 'off / on / on: the turn is the same bytes', seen.length === 3 ? `${seen[0].turn.length} / ${seen[1].turn.length} / ${seen[2].turn.length}` : '');
  const plans = readLines(path.join(LOGS, 'plan.jsonl')).filter((l) => l.report_id === 25 && l.cli);
  const keys = (l) => Object.keys(l).filter((k) => l[k] !== undefined).sort().join();
  ok(plans.length === 3 && keys(plans[1]) === keys(plans[0]) && keys(plans[2]) === keys(plans[0]) && plans.every((l) => l.turn_chars === plans[0].turn_chars && l.sys_hash === plans[0].sys_hash), 'plan.jsonl: the three lines have the same fields (no field added), the same turn_chars and sys_hash');
}
// ---- 4. second branch: the station in goal_now.where; a name only in can_do is not enough (the first line above)
await post(body(s015Report({ state: { work: { goal_now: { text: '수리하기', by: 'me', where: 'station:SalvageAndRepairStation@-1,-4' } } } }), 27));
obs = readLines(OBS);
ok(a3Of(obs.at(-1))?.status === 'first_input' && a3Of(obs.at(-1)).where?.[0]?.line === 'state.work.goal_now.where', `goal_now.where: first_input (${a3Of(obs.at(-1))?.status} ${a3Of(obs.at(-1))?.where?.[0]?.line})`);
const out2 = outText;
// ---- 5. A periodic order lookup needs the missing SQLite database; the station still comes from the files.
fs.rmSync(path.join(AIP, 'memsql.off'));   // the default: the mod writes the database
await post(body(s015Report({ wake: { trigger: 'periodic' } }), 28));
obs = readLines(OBS);
ok(obs.at(-1)?.backend?.join() === 'files,sqlite' && obs.at(-1).db?.ok === false && ['no_module', 'missing', 'not_ready'].includes(obs.at(-1).db.why) && a3Of(obs.at(-1))?.status === 'memory_only', `default (no memsql.off): db ${JSON.stringify(obs.at(-1)?.db)}, a3 still from the files`);
await stop();
ok(!/ExperimentalWarning|node:sqlite/i.test(out1 + out2), 'with memsql.off (observer off and on): no node:sqlite warning on stderr');
fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
