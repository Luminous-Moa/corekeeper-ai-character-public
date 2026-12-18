// scene-record.test.mjs — the scene record (scene-record.mjs) in the decision (plan.mjs createPlan with a fake chat; no CLI,
// no LLM, no game): off writes nothing; on writes one file with every field; the prompt is the same bytes on and off and with
// report_old / stock_old in the body and with goal_facts saying what the report says (the scene keeps it); dirty and the tree hash without git; the database path (memSqlRead on) keeps
// known.json, memSrc and dbSince; bridge.mjs makes the record and passes it (a started bridge with a fake CLI).
// Run: node test/scene-record.test.mjs   (needs the game graph: KG_DATA or Tools/knowledge/data; builds core-tests for
// the database part, as memsql-read.test.mjs)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import http from 'node:http';
import net from 'node:net';
import { spawn, execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { findGame, withTimeHelp } from '../memory.mjs';
import { createPlan } from '../plan.mjs';
import { createSelector } from '../select.mjs';
import { createSceneRecord, treeHashOf, viewFromJson } from '../scene-record.mjs';
import { goalFrom, eventsFrom, makePlanBody } from './report-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const { game, dir: KG } = findGame();
if (!game) { console.log('scene-record: needs the game graph (KG_DATA)'); process.exit(2); }

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'scene-record-'));
const W = 'd'.repeat(32), NOW = 1794320000, PLAY = 9000;
const LIVE = JSON.parse(fs.readFileSync(path.join(HERE, 'fixtures', 'select-live-20261111.json'), 'utf8'));
const id = (n) => +game.byName.get(n).slice(2);
function world(root) {
  const dir = path.join(root, W, 'claude');
  fs.mkdirSync(dir, { recursive: true });
  fs.copyFileSync(path.join(HERE, 'fixtures', 'select-live-20261111-events.jsonl'), path.join(dir, 'events.jsonl'));
  fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: PLAY }));
  fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: ['CopperWorkbench', 'Furnace', 'CopperOre', 'Wood', 'InventoryChest'].map(id), heldId: ['WoodMiningPick'].map(id), tiles: [], dropSrc: [], dropItem: [] }));
  fs.writeFileSync(path.join(dir, 'memory.json'), JSON.stringify({ baseSet: true, baseXY: [-40, 10] }));
  return root;
}
const root = world(path.join(T, 'AIPlayers'));
const tpl = fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8');
const briefRaw = withTimeHelp(tpl.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, '$1').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, ''), '- when ago_min:');

// one plan with its own selector, fake chat and scene record (logs: its own folder; mark: scene-record.on there or not)
function mk({ on, here = path.join(HERE, '..'), gitCmd = 'git', memRead = null, aiPlayers = root, memTime = true, cliVersions = null }) {
  const logs = fs.mkdtempSync(path.join(T, 'logs-'));
  if (on) fs.writeFileSync(path.join(logs, 'scene-record.on'), '');
  const seen = [], said = [];
  const rec = createSceneRecord({ logsDir: logs, cfg: {}, here, gameDir: KG, game, gitCmd, warn: (m) => said.push(m), cliVersions });
  const plan = createPlan({ MEMBERS: { claude: { cli: 'claude', name: 'Claude' } }, cfg: { prefetchTtlMin: 30, aiPlayers, memoryIndex: true, recall: true, recallBudget: {} },
    call: async (m, brief, turn) => { seen.push({ brief, turn }); return { ok: true, text: JSON.stringify({ decision: 'set', for: {}, goal: { do: 'craft', item: 'CopperMiningPick', count: 1 } }), ms: 5, detail: '', usage: { input: 1, output: 1 } }; },
    game, briefFor: () => 'BRIEF', busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) }, log: () => {}, recallLog: () => {},
    lat: { claude: [] }, p90Sec: () => 10, DEADLINE_SEC: 1e9, selector: createSelector({ game, briefRaw, cfg: {}, logsDir: logs }), memRead, memTime, sceneRecord: rec });
  const decide = async (rid, extra = {}, w = W) => plan(makePlanBody({ member: 'claude', world: w, report_id: rid, goal_rev: 22, report: structuredClone(LIVE[`r${rid}`].report), ...extra }), NOW * 1000);
  const scenes = async () => { await new Promise((r) => setTimeout(r, 300)); const d = path.join(logs, 'scenes'); return fs.existsSync(d) ? fs.readdirSync(d).map((f) => JSON.parse(fs.readFileSync(path.join(d, f), 'utf8'))) : []; };
  return { decide, seen, said, logs, scenes, rec };
}

// ---- off: nothing; on: one file with every field; the same prompt bytes
const off = mk({ on: false }), on = mk({ on: true });
for (const rid of [12, 13, 14]) { await off.decide(rid); await on.decide(rid); }
ok(!fs.existsSync(path.join(off.logs, 'scenes')), 'off: no logs/scenes folder, no file');
const S = await on.scenes();
ok(S.length === 3, `on: one scene file per decision (${S.length})`);
const KEYS = ['v', 'at', 'recvAt', 'member', 'name', 'world', 'report_id', 'goal_rev', 'trigger', 'bridge', 'body', 'select_in', 'mem_state', 'blocks', 'lastjoin_in', 'out', 'mem_cut', 'flags'];
const SEL = ['on', 'switches', 'memoryIndex', 'memTime', 'joinEnd', 'links', 'view0', 'widened_at_memory', 'hostName', 'memSrc', 'dbSince', 'lastKinds', 'lastLeft', 'prefetchedFlag', 'recall', 'canRecall', 'nowSec', 'reportUnix'];
const sc = S.find((x) => x.report_id === 14);
ok(sc && KEYS.every((k) => k in sc) && SEL.every((k) => k in sc.select_in), 'on: every top field and every select_in field', JSON.stringify(sc && KEYS.filter((k) => !(k in sc)).concat(SEL.filter((k) => !(k in sc.select_in)))));
ok(sc.bridge.commit && /^[0-9a-f]{40}$/.test(sc.bridge.commit) && /^[0-9a-f]{40}$/.test(sc.bridge.gitTree?.bridge) && /^[0-9a-f]{40}$/.test(sc.bridge.gitTree?.knowledge) && /^[0-9a-f]{16}$/.test(sc.bridge.treeHash) && typeof sc.bridge.dirty === 'boolean' && sc.bridge.gameDir === KG && sc.bridge.steamBuildId === game.game?.steamBuildId && sc.bridge.kgCurrent && sc.bridge.cliVersions === null,
  `bridge: commit, the git trees of ai-bridge and knowledge, the tree hash, dirty, the game graph folder, build, current.txt, cliVersions (${JSON.stringify(sc.bridge)})`);
{ const cv = mk({ on: true, cliVersions: { 'claude-cli': '2.1.335', 'codex-cli': '0.167.0-alpha.4.1' } });
  await cv.decide(12);
  const [cs] = await cv.scenes();
  ok(cs?.bridge?.cliVersions?.['claude-cli'] === '2.1.335' && cs?.bridge?.cliVersions?.['codex-cli'] === '0.167.0-alpha.4.1', 'bridge.cliVersions carried into scene record when given'); }
ok(sc.mem_state.play === PLAY && sc.mem_state.known_input?.seenId?.length === 5 && sc.mem_state.memory_json?.baseSet === true && sc.mem_cut.count === 27 && sc.mem_cut.lastId === Math.max(...fs.readFileSync(path.join(HERE, 'fixtures', 'select-live-20261111-events.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l).id)) && sc.mem_cut.utcTo === NOW,
  `mem_state and mem_cut (count ${sc.mem_cut.count}, last ${sc.mem_cut.lastId}, utcTo ${sc.mem_cut.utcTo})`);
const v0 = viewFromJson(sc.select_in.view0);
ok(v0 && v0.open instanceof Set && v0.open.size > 0 && sc.select_in.widened_at_memory === true && sc.select_in.memTime === true && sc.select_in.joinEnd === false, `view0 as Sets (${v0?.open?.size} open), widened at memory, memTime, joinEnd`);
ok(sc.out.turn === on.seen[2]?.turn && sc.out.brief === on.seen[2].brief && sc.out.sys_hash && sc.blocks.index.length > 0, 'out: the first input as the chat got it; blocks: the memory index');
ok(S.find((x) => x.report_id === 13)?.select_in.lastKinds.includes('craft') && S.find((x) => x.report_id === 13)?.select_in.lastLeft === 2, `lastKinds of the answer before (${JSON.stringify(S.find((x) => x.report_id === 13)?.select_in.lastKinds)})`);
ok(sc.select_in.reportUnix === null, 'reportUnix: null when the body has no report_unix');
// the bridge's now is body.report_unix (asOfSec); a report read 3 s before it came (the mod's hold) leaves these
// three decisions' fact lines as they were (r13·r14 carry the host order's memory-graph line): the prompt the same bytes; the scene
// keeps reportUnix beside the arrival's nowSec, and asOfSec of its body and recvAt is the read time (what rebuild.mjs uses)
{ const { asOfSec } = await import('../select.mjs');
  const GF_R = {
    12: goalFrom(LIVE.r12.report),
    13: goalFrom(LIVE.r13.report, { now: { do: 'give', item: 'CopperMiningPick', count: 1, count_is: '', mode: '', slot: -1 } }),
    14: goalFrom(LIVE.r14.report),
  };
  const EF_R = { 12: eventsFrom(LIVE.r12.report), 13: eventsFrom(LIVE.r13.report), 14: eventsFrom(LIVE.r14.report) };
  const refG = mk({ on: true });
  for (const rid of [12, 13, 14]) await refG.decide(rid, { goal_facts: GF_R[rid], events_facts: EF_R[rid] });
  const ru = mk({ on: true });
  for (const rid of [12, 13, 14]) await ru.decide(rid, { report_unix: NOW - 3, goal_facts: GF_R[rid], events_facts: EF_R[rid] });
  const rs = (await ru.scenes()).sort((a, b) => a.report_id - b.report_id), r0 = rs[0];
  ok(rs.length === 3 && rs.every((s) => s.select_in.reportUnix === NOW - 3 && s.body.report_unix === NOW - 3 && s.select_in.nowSec === NOW && asOfSec(s.body, s.recvAt) === NOW - 3)
      && ru.seen.every((x, i) => x.brief === refG.seen[i].brief && x.turn === refG.seen[i].turn) && refG.seen[2].turn.includes('기억 기록'),
    `report_unix (3 s before the arrival) in the body: reportUnix ${r0?.select_in.reportUnix} recorded, the prompt the same bytes (three decisions, the graph line among them)`);
  // goal_facts v6 + events_facts v2 carried in the scene; missing side values log warnings without report-text fallback
  const gs = await refG.scenes();
  ok(refG.seen.length === 3 && refG.seen[0].turn.includes('프로그램이 찾아 넣은 사실'),
    'goal_facts v6 + events_facts v2: fact lines built from structured side values');
  ok(gs.length === 3 && gs.every((s) => JSON.stringify(s.body.goal_facts) === JSON.stringify(GF_R[s.report_id]) && JSON.stringify(s.body.events_facts) === JSON.stringify(EF_R[s.report_id]) && s.out.select_log?.goal_facts_warning === undefined && s.out.select_log?.events_facts_warning === undefined)
      && S.every((s) => s.out.select_log?.goal_facts_warning?.startsWith('body.goal_facts missing') && s.out.select_log?.events_facts_warning?.startsWith('body.events_facts missing')),
    'the scene keeps body.goal_facts and body.events_facts as they came; the selection log warns only without them'); }
ok(off.seen.length === 3 && off.seen.every((x, i) => x.brief === on.seen[i].brief && x.turn === on.seen[i].turn), 'the prompt on and off: the same bytes (three decisions)');
{ const a = mk({ on: true }), b = mk({ on: false });
  await a.decide(14, { report_old: { trigger: 'x', gear_alert: 'old' }, stock_old: { scopes: {} } }); await b.decide(14);
  const s = (await a.scenes())[0];
  ok(a.seen[0].brief === b.seen[0].brief && a.seen[0].turn === b.seen[0].turn && s.body.report_old?.gear_alert === 'old' && s.body.stock_old, 'report_old / stock_old in the body: the prompt the same bytes, the scene keeps them'); }

// ---- dirty, and no git: the tree hash
{ const G = path.join(T, 'gitrepo'); fs.mkdirSync(G);
  const git = (...a) => execFileSync('git', ['-C', G, ...a], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] });
  git('init', '-q'); fs.writeFileSync(path.join(G, 'a.mjs'), 'x\n'); git('add', '.'); git('-c', 'user.name=t', '-c', 'user.email=t@t', 'commit', '-qm', 'a');
  const clean = mk({ on: true, here: G }); await clean.decide(12);
  fs.writeFileSync(path.join(G, 'a.mjs'), 'y\n'); fs.writeFileSync(path.join(G, 'untracked.mjs'), 'z\n');
  const dirty = mk({ on: true, here: G }); await dirty.decide(12);
  const [c0] = await clean.scenes(), [d0] = await dirty.scenes();
  ok(c0.bridge.dirty === false && d0.bridge.dirty === true && dirty.said.some((m) => /WARNING: the bridge has uncommitted changes/.test(m)) && !clean.said.some((m) => /WARNING/.test(m)),
    'dirty: a changed tracked file marks dirty:true and warns once on the console; an untracked file alone does not');
  const N = path.join(T, 'nogit'); fs.mkdirSync(path.join(N, 'logs'), { recursive: true });
  fs.writeFileSync(path.join(N, 'a.mjs'), 'x\r\n'); fs.writeFileSync(path.join(N, 'config.json'), '{}'); fs.writeFileSync(path.join(N, 'logs', 'b.mjs'), 'b');
  const ng = mk({ on: true, here: N, gitCmd: path.join(T, 'no-such-git') }); await ng.decide(12);
  const [n0] = await ng.scenes();
  const N2 = path.join(T, 'nogit2'); fs.mkdirSync(N2); fs.writeFileSync(path.join(N2, 'a.mjs'), 'x\n');
  ok(n0.bridge.commit === null && /^[0-9a-f]{16}$/.test(n0.bridge.treeHash) && n0.bridge.treeHash === treeHashOf(N2), `git fails: treeHash of the bridge files (${n0.bridge.treeHash}; CRLF, config.json and logs/ left out)`); }

// ---- the database path (memSqlRead on): known.json read once, memSrc and dbSince kept
{ const { makeWorld, replayWorld } = await import('./memdb-equal.mjs');
  const R = path.join(T, 'dbworld'), Wd = 'e'.repeat(32);
  makeWorld(R, Wd, game, { clean: true });
  const out = replayWorld(path.join(R, Wd), path.join(R, Wd, 'memory.sqlite'));
  ok(/REPLAY OK/.test(out), 'the made-up world replayed into memory.sqlite');
  const db = mk({ on: true, aiPlayers: R, memRead: { mode: () => 'on', compare: () => false, logsDir: T, state: new Map() } });
  await db.decide(12, {}, Wd);
  const [d] = await db.scenes();
  ok(d && d.select_in.memSrc === 'db' && d.select_in.dbSince > 0 && d.mem_state.known_input && Array.isArray(d.mem_state.known_input.seenId) && d.mem_cut.file?.count > 0 && d.mem_cut.file.lastId != null,
    `database path: memSrc ${d?.select_in.memSrc}, dbSince ${d?.select_in.dbSince}, known_input from known.json (${d?.mem_state.known_input?.seenId?.length} seen), the files' index beside the database's (${JSON.stringify(d?.mem_cut)})`); }

// ---- bridge.mjs: the record made and passed (a started bridge, fake CLI, the mark file in its logs)
{ const B = path.join(T, 'bridge'), logs = path.join(B, 'logs'); fs.mkdirSync(logs, { recursive: true });
  fs.writeFileSync(path.join(logs, 'scene-record.on'), '');
  fs.writeFileSync(path.join(B, 'config.json'), JSON.stringify({ aiPlayers: root, kgData: KG, memSqlRead: 'off' }));
  fs.writeFileSync(path.join(B, 'fake.mjs'), 'export default async () => ({ ok: true, text: \'{"decision":"hold"}\', ms: 1, detail: "" });');
  const PORT = await new Promise((res, rej) => { const s = net.createServer(); s.unref(); s.on('error', rej); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => res(p)); }); });
  const child = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], { env: { ...process.env, AI_BRIDGE_HOME: B, AI_BRIDGE_PORT: String(PORT), AI_BRIDGE_CONFIG: path.join(B, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(B, 'fake.mjs'), MEM_FRONT: '0', AI_BRIDGE_MEMBERS: 'claude', AI_BRIDGE_LOGS: logs }, stdio: ['ignore', 'pipe', 'pipe'] });
  let text = ''; child.stdout.on('data', (d) => (text += d)); child.stderr.on('data', (d) => (text += d));
  await new Promise((r) => { const t = setInterval(() => { if (text.includes('listening')) { clearInterval(t); r(); } }, 50); setTimeout(() => { clearInterval(t); r(); }, 20000); });
  const body = JSON.stringify(makePlanBody({ member: 'claude', world: W, report_id: 12, goal_rev: 22, report: LIVE.r12.report }));
  await new Promise((r) => { const q = http.request({ host: '127.0.0.1', port: PORT, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json' } }, (res) => { res.resume(); res.on('end', r); }); q.on('error', r); q.end(body); });
  await new Promise((r) => setTimeout(r, 500));
  child.kill();
  const files = fs.existsSync(path.join(logs, 'scenes')) ? fs.readdirSync(path.join(logs, 'scenes')) : [];
  ok(files.length === 1 && /scene record ON/.test(text), `bridge.mjs: one scene file in AI_BRIDGE_LOGS/scenes and the start line (${files.join(',')})`); }

try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* a file still open */ }
console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exitCode = fails ? 1 : 0;
