// memsql-read.test.mjs — the read switch memSqlRead in the decision (기억 SQLite B8·B10, 2026-11-24; design
// work/2026-11/2026-11-16-기억조회이전/design-v3.md 3.3, 4.1 B8 / B10, design.md 4.4·6·7, design-v2.md 5, 8 Q5). E5 wiring:
// plan.mjs's createPlan with a fake chat over the E1 made-up world replayed into its memory.sqlite (memdb-equal.mjs):
//   off      memsql-read.mjs never imported, plan.jsonl without mem_src, the reply without memdb_note, the turn the same bytes
//            as without the switch at all; nothing logged or printed
//   shadow   the answer from the files (the same turn), the database read and compared (G1 G2 G3 mismatch 0), mem_src file
//   on       the answer from the database (mem_src db) and the same turn as the files'; rejected_shared and pre_line send the
//            decision to the files (the heard lines are read for every decision)
//   checks   stale (a line the database lacks: waited 1 s in all) / gap / rejected / schema 3 / generation / missing / pre_b1
//            send that decision only to the files; a gap or a rejected batch accepted by logs/memsql-gap-accept goes back to
//            the database; the +2 exception only for the join's session_end or the Load's unknown end (B1 review S4)
//   notes    the console line and the chat note (on: memdb_note) when the member's state changes, not on every decision
//   log      one memsql-read.jsonl line per decision (off: none)
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { registerHooks } from 'node:module';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual as equal } from 'node:util';
import { buildCoreTests } from './core-build.mjs';
import { makeWorld, replayWorld, stripNew, tmpDir } from './memdb-equal.mjs';
import { createMemoryOpener, findGame } from '../memory.mjs';
import { runQuery } from '../memquery.mjs';
import { createPlan } from '../plan.mjs';
import { _dropCaches } from '../memstore-db.mjs';
import { LINKS } from '../memderive.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const game = findGame().game;
if (!game) { console.log('memsql-read: needs the game graph (KG_DATA)'); process.exit(2); }
if (process.env.AI_MEMGRAPH_LINKS) { console.log('memsql-read: unset AI_MEMGRAPH_LINKS'); process.exit(2); }

// which bridge modules get imported (off: memsql-read.mjs never)
const imported = new Set();
registerHooks({ resolve(spec, ctx, next) { const r = next(spec, ctx); if (/memsql-read\.mjs|memstore-db\.mjs/.test(r.url)) imported.add(path.basename(new URL(r.url).pathname)); return r; } });

const T = tmpDir('memsql-read-'), root = path.join(T, 'AIPlayers'), world = 'e'.repeat(32), logs = path.join(T, 'logs');
fs.mkdirSync(logs, { recursive: true });
makeWorld(root, world, game, { clean: true });
const dbFile = path.join(root, world, 'memory.sqlite'), pristine = path.join(T, 'pristine.sqlite');
const out = replayWorld(path.join(root, world), pristine);
ok(/REPLAY OK/.test(out), 'the made-up world replayed');
const evFile = path.join(root, world, 'claude', 'events.jsonl'), evText = fs.readFileSync(evFile, 'utf8');
const resetDb = (edit) => {
  for (const f of [dbFile, `${dbFile}-wal`, `${dbFile}-shm`]) if (fs.existsSync(f)) fs.rmSync(f);
  fs.copyFileSync(pristine, dbFile);
  if (edit) { const w = new DatabaseSync(dbFile); try { w.exec('PRAGMA foreign_keys = OFF'); edit(w); } finally { w.close(); } }
  _dropCaches();
};
const { DatabaseSync } = await import('node:sqlite');

// the plan with a fake chat that keeps the turns it got
const turns = [], logLines = [];
const fake = async (member, brief, turn) => { turns.push(turn); return { ok: true, text: JSON.stringify({ decision: 'hold', why: 'w', say: 's' }), ms: 5, detail: '', usage: { input: 1, output: 1 }, model: 'fake', effort: 'low' }; };
let mode = 'off', compare = false, frontOn = false;
const memRead = { mode: () => mode, compare: () => compare, logsDir: logs, state: new Map() };
const front = { on: () => frontOn, newOn: () => true, run: async () => ({ log: { need: false }, place: () => ({ block: '', failRefs: [] }) }), skip: () => {} };
const mk = (read, lastJoin = null) => createPlan({ MEMBERS: { claude: { cli: 'claude', name: 'Claude' } }, cfg: { prefetchTtlMin: 30, aiPlayers: root, recall: false }, call: fake, game,
  briefFor: () => 'BRIEF', busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) }, log: (o) => logLines.push(JSON.parse(JSON.stringify(o))), recallLog: () => {},
  front, memRead: read, lastJoin });
const plain = mk(null), plan = mk(memRead);
let rid = 0;
const said = [];
const origLog = console.log;
const decide = async (p = plan, { aborted = () => false, w = world } = {}) => {
  rid++;
  const body = { member: 'claude', world: w, report_id: 7, goal_rev: 1, report: { wake: { trigger: 'goal_done' }, state: { body: { me: { hp: '100/100', tile: '3,4' } } } } };
  const lines0 = said.length;
  console.log = (...a) => { const s = a.join(' '); if (/memory sqlite/.test(s)) said.push(s); else origLog(...a); };
  try { const r = await p(body, Date.now(), aborted); return { ...r, turn: turns.at(-1), line: logLines.at(-1), said: said.slice(lines0) }; } finally { console.log = origLog; }
};
const readLog = () => { try { return fs.readFileSync(path.join(logs, 'memsql-read.jsonl'), 'utf8').trim().split('\n').filter(Boolean).map((l) => JSON.parse(l)); } catch { return []; } };

resetDb();
// ---- off
const base = await decide(plain);
const off = await decide();
{ const a = off.turn.replace(/보고 번호 \d+/g, ''), b = base.turn.replace(/보고 번호 \d+/g, ''), i = [...a].findIndex((ch, k) => ch !== b[k]);
  ok(a === b, "off: the same turn as a plan without the switch", `at ${i} of ${a.length}/${b.length}: ${JSON.stringify(a.slice(Math.max(0, i - 40), i + 60))} / ${JSON.stringify(b.slice(Math.max(0, i - 40), i + 60))}`); }
ok(!('mem_src' in off.line) && !('memdb_note' in off.out) && JSON.stringify(Object.keys(off.out)) === JSON.stringify(Object.keys(base.out)), 'off: no mem_src in plan.jsonl, no memdb_note, the reply\'s keys as before');
ok(!imported.size && !readLog().length && !off.said.length, `off: memsql-read.mjs / memstore-db.mjs not imported, nothing logged or printed (${[...imported].join(',') || 'none'})`);
const offTurn = off.turn;
const sameTurn = (t) => t.replace(/보고 번호 \d+/g, '') === offTurn.replace(/보고 번호 \d+/g, '');
// the turn holds no memory index: without a search the database's turn is the files' byte for byte (when its records start is
// said in the results, below)

// ---- shadow
mode = 'shadow';
const sh = await decide();
let L = readLog().at(-1);
ok(sameTurn(sh.turn) && sh.line.mem_src === 'file' && !('memdb_note' in sh.out), `shadow: answered from the files (the same turn), mem_src ${sh.line.mem_src}`);
ok(imported.has("memsql-read.mjs") && L && L.mode === "shadow" && L.src === "files" && !L.fallback && L.cmp && L.cmp.mismatch === 0 && L.cmp.g1.common > 0 && L.cmp.g1.index === true && L.cmp.g4?.compared > 0 && L.cmp.g4.mismatch === 0,
  `shadow: one log line, the database compared — G1 ${JSON.stringify(L?.cmp?.g1)}, G2 ${JSON.stringify(L?.cmp?.g2)}, G3 ${JSON.stringify(L?.cmp?.g3)}, G4 (B11) ${JSON.stringify(L?.cmp?.g4)}`);
ok(sh.said.some((s) => /memory sqlite read shadow/.test(s)), `shadow: "ai-bridge: memory sqlite read shadow" once (${sh.said.join(' | ')})`);

// ---- on, LINKS off: the database answers
mode = 'on';
const on1 = await decide();
L = readLog().at(-1);
ok(on1.line.mem_src === 'db' && L.src === 'db' && !L.fallback && sameTurn(on1.turn), `on: the database answers (mem_src ${on1.line.mem_src}) with the same turn byte for byte`);
ok(L.boundary && L.boundary.schema === 6 && L.checks.F === L.checks.D && L.n.db_ev === L.n.files_ev && L.n.rel_diff === 0 && typeof L.ms.db_open === 'number',
  `on: the log line — boundary ${JSON.stringify(L.boundary)}, checks ${JSON.stringify(L.checks)}, n ${JSON.stringify(L.n)}, ms ${JSON.stringify(L.ms)}`);
ok(!on1.said.some((s) => /fallback|back to db/.test(s)), 'on: nothing said while the state stays db');
{ // (d): a context of the database with dbSince — the result head's range and the "no record" lines say since when; without it
  // (the files, shadow, compare, memdb-equal) every byte as before
  const { context, contextOf, runQueries } = await import('../memory.mjs');
  const { readDb, DbStore } = await import('../memstore-db.mjs');
  const { clockAbs } = await import('../memrender.mjs');
  _dropCaches();
  const r = readDb({ file: dbFile, world, member: 'claude', game, joinEnd: true });
  const fc = context({ root, world, member: 'claude', game, tile: [3, 4] });
  const mk = (since) => { const c = contextOf(new DbStore(r, fc.store.state), { world, member: 'claude', game, tile: [3, 4] }); if (since) c.dbSince = since; return c; };
  const qs = [{ q: 'about', target: 'o:99998' }, { q: 'goal', key: 'craft:NoSuchThing' }, { q: 'near', place: '9999,9999' }];
  const plain = mk(null), n = plain.store.meta().count, plainT = runQueries(plain, qs).text, sinceT = runQueries(mk(r.since), qs).text, at = clockAbs(r.since);
  const scope = `이 캐릭터의 기억 DB 기록 ${n}개(기억 DB의 겪은 일은 ${at}부터 — 보고의 쓰러짐 기록·들은 말은 그 전 것도 있음)`;
  const undo = sinceT.replace(scope, `이 캐릭터의 전 기간 기록 ${n}개`)
    .split(`(기억 DB의 겪은 일은 ${at}부터)`).join('').split(`(기억 DB의 겪은 일은 ${at}부터 — 겪지`).join('(겪지');
  // review-chatinc-2: a t range wholly before the database's first record — its events unknown (memTime on); one across it — the part before not there
  const day = (u) => { const d = new Date(u * 1000); return `${d.getMonth() + 1}/${d.getDate()}`; };
  const tq = (c, t) => { c.memTime = true; c.recvAt = (r.since + 3600) * 1000; return runQueries(c, [{ q: 'when', t }]).text; };
  const tBefore = tq(mk(r.since), [day(r.since - 6 * 86400), day(r.since - 5 * 86400)]), tAcross = tq(mk(r.since), [day(r.since - 86400), day(r.since)]), tPlain = tq(mk(null), [day(r.since - 6 * 86400), day(r.since - 5 * 86400)]);
  ok(tBefore.includes(`기억 DB의 겪은 일은 ${at}부터라 이 구간 사건은 알 수 없음 — 보고의 쓰러짐 기록·들은 말은 그 전 것도 있음`) && tAcross.includes(`기억 DB의 겪은 일은 ${at}부터라 그 앞 사건은 없음`) && !/기억 DB/.test(tPlain),
    `(d) a t range before the database's first record: unknown, not none; across it: the part before not there; the files' context: as before [${tBefore.split('\n')[1]?.slice(0, 120)} | ${tAcross.split('\n')[1]?.slice(0, 120)}]`);
  ok(r.since > 0 && undo === plainT && plainT.includes(`전 기간 기록 ${n}개`) && sinceT.includes(scope) && /기록 없음\(기억 DB의 겪은 일은 \d+\/\d+ \d\d:\d\d부터/.test(sinceT),
    `(d) the database's context with dbSince (${at}): the range and "no record" say since when, nothing else changes; without it the bytes of before [${sinceT.split('\n').filter((l) => /부터/.test(l)).map((l) => l.slice(0, 90)).join(' | ')}]`);
}

// ---- on, LINKS on (B11, design 2.7): the database answers with its LINKS sections and heard lines — the turn is the files'
frontOn = true;
const baseL = await decide(plain), lk1 = await decide(), lk2 = await decide();
L = readLog().at(-1);
{ const a = lk1.turn.replace(/보고 번호 \d+/g, ''), b = baseL.turn.replace(/보고 번호 \d+/g, ''), i = [...a].findIndex((ch, k) => ch !== b[k]);
  ok(lk1.line.mem_src === 'db' && L.src === 'db' && !L.fallback && L.boundary && a === b, `on, the front on: the database answers (mem_src ${lk1.line.mem_src}) with the files' turn byte for byte`,
    `at ${i}: ${JSON.stringify(a.slice(Math.max(0, i - 40), i + 60))} / ${JSON.stringify(b.slice(Math.max(0, i - 40), i + 60))}`); }
ok(!lk1.said.length && !lk2.said.length && !('memdb_note' in lk1.out) && !fs.readFileSync(path.join(logs, 'memsql-read.jsonl'), 'utf8').includes('"links"'), 'on (LINKS on): no fallback links any more, nothing said, no note');
// review 사소-5: LINKS off — the LINKS sources are not read (shadow above: G4 skipped); on — read, G4 compares them
mode = 'shadow';
await decide();
L = readLog().at(-1);
ok(L.cmp?.g4?.compared > 20 && !Object.keys(L.cmp.g4.kinds).length && !L.cmp.g4.mismatch && typeof L.ms.db_links === 'number', `shadow (LINKS on): G4 compares spatial and heard — ${JSON.stringify(L.cmp?.g4)}`);
mode = 'on';
// G4's narrowed H6 and its H8 (review 중요-1·2): fake stores over the same lists
{
  const { g4 } = await import('../memsql-read.mjs');
  const tl = (rows) => ({ rows: () => rows, index: {} });
  const ev = (t, play) => ({ id: t, t, play, kind: 'tick' });
  const h = (id, t) => ({ h: { id, t, plays: {}, text: 'x' }, n: 0, play: null });
  const sp = (exits) => ({ stations: [], ores: [], chests: [], farm: [], water: [], exits, avoid: [], finds: [], noDamage: [], seen: new Set(), findsKept: false });
  // review-2 중요-1: H6 only inside the member's hold / on / off windows (its command notices), never for a quiet stretch alone
  const cmd = (t, text) => ({ id: `n${t}`, t, notice: true, noticeKind: 'command', fromId: 'claude', text });
  const mk = (rows, exits, lines, at, notices = []) => ({ ...tl(rows), member: 'claude', spatial: () => sp(exits), heard: () => ({ lines, lastT: 5000, notices: () => notices }), exitTimes: () => at || new Map(), savedAt: (n) => (n === 'travel-memory.json' ? now - 10 : 0) });
  const rows = [ev(1000, 0), ev(1010, 10), ev(1020, 20), ev(2000, 30), ev(2100, 40), ev(4000, 50)];   // quiet 1020..2000 (no hold), held 2100..4000
  const holdN = [cmd(2105, '[시험용] Claude 정지(hold) 켬: …'), cmd(3900, '[시험용] Claude 정지(hold) 끔: …')];
  const x = (seq, visits) => ({ key: 'g:1,1:E', x: 1, y: 1, dir: 'E', outcome: 'o', steps: 1, visits, seq });
  const now = 3000;
  const r0 = g4(mk(rows, [], [], null, holdN), mk(rows, [], [h('q', 1500)], null, holdN), now);
  ok(!r0.kinds.H6 && r0.mismatch === 1 && /heard q/.test(r0.first), `G4: an audience difference in a long quiet stretch with no hold / on of the member is a mismatch (${JSON.stringify(r0)})`);
  const r1 = g4(mk(rows, [x(5, 1)], [h('a', 1015)], null, holdN), mk(rows, [x(6, 2)], [h('a', 1015), h('b', 2150), h('c', 1012)], new Map([['g:1,1:E', now - 4]]), holdN), now);
  ok(r1.kinds.H6 === 1 && r1.kinds.H8 === 1 && r1.mismatch === 1 && /heard c/.test(r1.first), `G4: a one-side heard line right after the member's hold notice is H6, one elsewhere a mismatch; an exit the database has newer within ${10 + 5} s is H8 (${JSON.stringify(r1)})`);
  // B13 fix (HEAD 2026-11-24): H6 only at the hold's two edges — the start (2105 + the slack 60 + 5) and the end (3900 to its first
  // event after, 4000, + 5); a line in the middle of the hold on one side only is a mismatch
  const rm = g4(mk(rows, [], [], null, holdN), mk(rows, [], [h('m', 3000)], null, holdN), now), re = g4(mk(rows, [], [], null, holdN), mk(rows, [], [h('e', 3990), h('s', 2168)], null, holdN), now);
  ok(!rm.kinds.H6 && rm.mismatch === 1 && /heard m/.test(rm.first) && re.kinds.H6 === 2 && !re.mismatch, `G4: a hold's middle is a mismatch, its two edges H6 (${JSON.stringify([rm, re])})`);
  const r2 = g4(mk(rows, [x(5, 1)], []), mk(rows, [x(6, 2)], [], new Map([['g:1,1:E', now - 60]])), now);
  ok(!r2.kinds.H8 && r2.mismatch === 1, `G4: the same exit difference with its event before the travel file's save (60 s ago, saved 10 s ago) is a mismatch (${JSON.stringify(r2)})`);
  // B13 재실기 R2 (HEAD): grok's aborted exit — its result 77 s ago, the travel file last saved 90 s ago (no travel skill since): H8;
  // the same with the file saved 30 s ago (after the result) and still different: a mismatch
  const mk2 = (exits, at, saved) => ({ ...mk(rows, exits, [], at), savedAt: (n) => (n === 'travel-memory.json' ? saved : 0) });
  const g77 = g4(mk2([x(5, 1)], null, now - 90), mk2([x(6, 1)], new Map([['g:1,1:E', now - 77]]), 0), now);
  const g77s = g4(mk2([x(5, 1)], null, now - 30), mk2([x(6, 1)], new Map([['g:1,1:E', now - 77]]), 0), now);
  ok(g77.kinds.H8 === 1 && !g77.mismatch && !g77s.kinds.H8 && g77s.mismatch === 1, `G4 H8 by the file's save: the result 77 s ago, the travel file saved before it — H8; saved after it and still different — a mismatch (${JSON.stringify([g77, g77s])})`);
}
// B13 live G1 (fix-result.md 2): the memory_index's heard row counts the heard lines, so a heard line on one side only (G4's
// H6 in the live run: gemini 3, claude 21 lines) made G1 say memory_index although every event row was the same. G1 now finds
// that an index the same with the files' heard lines differs by those alone (index_heard) and leaves it to G4's verdict
{
  const { g1Heard } = await import('../memsql-read.mjs');
  const a = (o = {}) => ({ window: 0, common: 3, lag: 0, file_lost: 0, mismatch: 0, index: true, index_heard: true, ...o });
  const h6 = g1Heard(a(), { kinds: { H6: 3, H7: 13 }, mismatch: 0 }), none = g1Heard(a(), { kinds: { H7: 1 }, mismatch: 0 }), bad = g1Heard(a(), { kinds: { H6: 1 }, mismatch: 1, heard_mismatch: 1, first: 'exits x differs' });
  const ah = g1Heard(a(), { kinds: { H7: 1 }, mismatch: 0, file_ahead: 1, heard_ahead: 1 });
  ok(ah.mismatch === 0 && !ah.kinds && ah.index_heard_ahead === true, `G1 (fix-review 사소-2): the files' newer heard lines alone — no kind name (the live tally's list), index_heard_ahead (${JSON.stringify(ah)})`);
  ok(h6.mismatch === 0 && h6.kinds?.H6 === 1 && none.mismatch === 1 && none.first === 'memory_index (heard lines)' && bad.mismatch === 1 && g1Heard({ mismatch: 0 }, {}).mismatch === 0,
    `G1: an index differing by its heard lines alone is H6 when G4's one-side heard lines are H6, a mismatch when G4 found none or a heard mismatch (${JSON.stringify([h6, none, bad])})`);
  // the decision: claude's audience of one world talk line taken out of the database — the events the same, the index's heard
  // row one line shorter: index_heard (old code: mismatch 'memory_index'), the line itself G4's (no hold here: a mismatch)
  resetDb((w) => w.exec(`DELETE FROM utterance_audience WHERE member_id = 'claude' AND utterance_id = (SELECT a.utterance_id FROM utterance_audience a JOIN utterances u ON u.utterance_id = a.utterance_id
    WHERE a.member_id = 'claude' AND json_extract(u.line_json, '$.role') <> 'notice' AND json_extract(u.line_json, '$.from_id') NOT IN ('claude', 'host') ORDER BY u.file_line LIMIT 1)`));
  mode = 'shadow';
  await decide();
  const G = readLog().at(-1).cmp;
  ok(G?.g1?.index_heard === true && G.g1.first === 'memory_index (heard lines)' && G.g1.common > 0 && G.g4.heard_mismatch === 1 && /^heard .* in the files only$/.test(G.g4.first || ''),
    `G1: one heard line on one side only — G1 index_heard (not a memory_index of its own), G4 the line (${JSON.stringify({ g1: G?.g1, g4: G?.g4 })})`);
  mode = 'on';
}
// B13 live G4 (fix-result.md 3): (a) grok's dead end g:-78,41:E "differs" for 7 decisions — a near query marked `home` on
// FileStore's exit records, which travel-memory.json's cache keeps between decisions; (b) claude's `cells` — a cell visited
// first in the database (memory.json saves every 30 s) while the seen cells were the same was a mismatch
{
  const { g4 } = await import('../memsql-read.mjs');
  const { context, runQueries } = await import('../memory.mjs');
  const { readDb, DbStore } = await import('../memstore-db.mjs');
  const saved = { ...LINKS };
  LINKS.spatial = LINKS.text = LINKS.heard = true;
  resetDb();
  const one = (q) => {
    const fc = context({ root, world, member: 'claude', game, tile: [3, 4] });
    if (q) runQueries(fc, [{ q: 'near' }]);
    const r = readDb({ file: dbFile, world, member: 'claude', game, joinEnd: true });
    return { fc, res: g4(fc.store, new DbStore(r, fc.store.state)) };
  };
  const a = one(false), b = one(true), c = one(false);
  ok(b.fc._sp?.dead?.some((e) => e.key === 'g:5,5:N' && typeof e.home === 'boolean') && !a.res.mismatch && !b.res.mismatch && !c.res.mismatch && c.res.compared === a.res.compared
    && !('home' in (c.fc.store.spatial().exits.find((e) => e.key === 'g:5,5:N') || { home: 1 })),
    `G4: a near query marks the dead ends on its own copies — the next decision's file exits are as read (no 'home'), no exit differs (${JSON.stringify([a.res, b.res, c.res])})`);
  Object.assign(LINKS, saved);
  const sp = (seen) => ({ stations: [], ores: [], chests: [], farm: [], water: [], exits: [], avoid: [], finds: [], noDamage: [], seen: new Set(seen), findsKept: false });
  const NOW = 2000000000;
  // Separate mtimes: memory.json saved 100 s ago, travel-memory.json saved 37 s ago — cells seen must use travel-memory.json!
  const st = (s, at = new Map()) => ({ member: 'claude', spatial: () => s, heard: () => { throw new Error('off'); }, exitTimes: () => new Map(), cellTimes: () => at, savedAt: (n) => (n === 'travel-memory.json' ? NOW - 37 : n === 'memory.json' ? NOW - 100 : 0) });
  const v = g4(st(sp(['1,1', '2,1'])), st(sp(['1,1', '2,1', '3,1']), new Map([['seen|3,1', NOW - 10]])), NOW);
  const s2 = g4(st(sp(['1,1', '2,1'])), st(sp(['1,1', '3,1']), new Map([['seen|3,1', NOW - 5]])), NOW);
  ok(v.mismatch === 0 && v.db_ahead === 1 && s2.mismatch === 1 && /^cells seen 2,1 in the files only/.test(s2.first) && s2.db_ahead === 1,
    `G4 cells: a seen tile in the database only first seen 10 s ago is db_ahead; a seen tile in the files only is a mismatch though the database has another (${JSON.stringify([v, s2])})`);
  // A database-only tile first seen before travel-memory.json's last save (37 s ago; slack 3 s) is a mismatch even when after memory.json's save (100 s ago)
  const o40 = g4(st(sp(['1,1'])), st(sp(['1,1', '2,1']), new Map([['seen|2,1', NOW - 40]])), NOW);
  const o35 = g4(st(sp(['1,1'])), st(sp(['1,1', '4,4']), new Map([['seen|4,4', NOW - 35]])), NOW);
  const oNo = g4(st(sp(['1,1'])), st(sp(['1,1', '4,4'])), NOW);
  ok(o40.mismatch === 1 && o40.db_ahead === 0 && /^cells seen 2,1 in the database only before travel-memory.json's save/.test(o40.first) && o35.mismatch === 0 && o35.db_ahead === 1 && oNo.mismatch === 1,
    `G4 cells (travel-memory.json saved 37 s ago vs memory.json 100 s ago): 40 s old is mismatch, 35 s db_ahead, no time mismatch (${JSON.stringify([o40, o35, oNo])})`);
}
// B13 재실기 R2 (HEAD 2026-11-24): a thing gone in the database before memory.json's next save — the live ores (0.7 / 7 s), the water
// (4 s) and the furnace taken by arena clear (1 s) — is db_ahead when gone after memory.json's last save (here 20 s ago), a mismatch
// when gone before it (HEAD: the file's save time, not a fixed window); the gone key carries the kind's number (fix2-review 사소-4)
{
  const { g3, g4 } = await import('../memsql-read.mjs');
  const NOW = 2000000000;
  const mem = { stationId: [4004], stationXY: [-83, 29], stationSeen: [NOW - 100], oreId: [1500, 1500], oreXY: [-111, 11, -1, -1], oreSeen: [NOW - 90, NOW - 90] };
  const fs3 = { mem: () => mem, savedAt: (n) => (n === 'memory.json' ? NOW - 20 : 0) };   // memory.json saved 20 s ago
  const pt = new Map([['ore|1500|-1,-1', { t: NOW - 90, snapshot: false }]]);
  const inW = g3(fs3, { pointTimes: pt, goneAt: new Map([['station|4004|-83,29', NOW - 1], ['ore|1500|-111,11', NOW - 7]]) }, { nowSec: NOW });
  const out = g3(fs3, { pointTimes: pt, goneAt: new Map([['station|4004|-83,29', NOW - 40], ['ore|1500|-111,11', NOW - 7]]) }, { nowSec: NOW });
  const kind = g3(fs3, { pointTimes: pt, goneAt: new Map([['station|1300|-83,29', NOW - 1], ['ore|1500|-111,11', NOW - 7]]) }, { nowSec: NOW });   // another kind gone on that tile
  ok(inW.mismatch === 0 && inW.db_ahead === 2 && inW.db_ahead_gone === 2 && out.mismatch === 1 && /station\|4004\|-83,29 in memory.json only/.test(out.first) && kind.mismatch === 1 && inW.ahead_ages?.join() === '1,7' && inW.saved?.mem === NOW - 20,
    `G3: gone in the database 1 s / 7 s ago — db_ahead (their ages and the file's save kept); 40 s ago — a mismatch; another kind gone on the tile — a mismatch (${JSON.stringify([inW, out, kind])})`);
  const sp = (o) => ({ stations: [], ores: [], chests: [], farm: [], water: [], exits: [], avoid: [], finds: [], noDamage: [], seen: new Set(), findsKept: false, ...o });
  const st = (s, gone) => ({ member: 'claude', spatial: () => s, heard: () => { throw new Error('off'); }, exitTimes: () => new Map(), cellTimes: () => new Map(), goneTimes: () => gone || new Map(), savedAt: (n) => (n === 'memory.json' ? NOW - 20 : 0) });
  const fileSp = sp({ water: [{ x: -66, y: -34, t: NOW - 100 }, { x: 0, y: 0, t: NOW - 100 }], ores: [{ kind: 'ore', id: 1500, key: 'o:1500', x: -113, y: 7, seen: NOW - 50, placed: false }] });
  const dbSp = sp({ water: [{ x: 0, y: 0, t: NOW - 100 }] });
  const w4 = g4(st(fileSp), st(dbSp, new Map([['water||-66,-34', NOW - 4], ['ore|1500|-113,7', NOW - 1]])), NOW);
  const o4 = g4(st(fileSp), st(dbSp, new Map([['water||-66,-34', NOW - 36], ['ore|1500|-113,7', NOW - 1]])), NOW);
  ok(w4.mismatch === 0 && w4.db_ahead_gone === 2 && o4.mismatch === 1 && /water \|\|-66,-34 in the files only/.test(o4.first),
    `G4: water / ore gone in the database 4 s / 1 s ago — db_ahead; the water 36 s ago — a mismatch (${JSON.stringify([w4, o4])})`);
  // fix2-review 중요-1 (HEAD): no memory.json — nothing let through as db_ahead, counted file_missing; after the game (final) what the
  // file never got — file_never_saved, not db_ahead, not a kind
  const noFile = { ...st(fileSp, new Map([['water||-66,-34', NOW - 4], ['ore|1500|-113,7', NOW - 1]])), savedAt: () => 0 };
  const m4 = g4(noFile, st(dbSp, new Map([['water||-66,-34', NOW - 4], ['ore|1500|-113,7', NOW - 1]])), NOW);
  const f4 = g4(st(fileSp), st(dbSp, new Map([['water||-66,-34', NOW - 4], ['ore|1500|-113,7', NOW - 1]])), NOW, { final: true });
  ok(m4.file_missing === 2 && !m4.db_ahead && !m4.mismatch && f4.file_never_saved === 2 && !f4.db_ahead && !f4.mismatch && !Object.keys(f4.kinds).length && /water|ores/.test(f4.first_never_saved),
    `G4: no memory.json — file_missing 2 (never db_ahead); final — file_never_saved 2 (${JSON.stringify([m4, f4])})`);
  // fix2-review 사소-5: an exit the file has newer (more visits) is never H8, even with the database's event after the save
  const ex = (visits, seq) => ({ key: 'g:1,1:E', x: 1, y: 1, dir: 'E', outcome: 'o', steps: 1, visits, seq });
  const se = (exits, saved, at) => ({ ...st(sp({ exits })), savedAt: (n) => (n === 'travel-memory.json' ? saved : NOW - 20), exitTimes: () => at || new Map() });
  const dn = g4(se([ex(1, 5)], NOW - 90), se([ex(2, 6)], 0, new Map([['g:1,1:E', NOW - 77]])), NOW), up = g4(se([ex(3, 7)], NOW - 90), se([ex(2, 6)], 0, new Map([['g:1,1:E', NOW - 77]])), NOW);
  const fe = g4(se([ex(1, 5)], NOW - 90), se([ex(2, 6)], 0, new Map([['g:1,1:E', NOW - 77]])), NOW, { final: true });
  // fix2-review 사소-1 (race.mjs): the files' save times are read before their contents (a save between makes a file look older)
  const calls = [];
  const rc = { ...se([ex(1, 5)], NOW - 90), savedAt: (n) => { calls.push('saved:' + n); return NOW - 90; }, spatial: () => { calls.push('spatial'); return sp({ exits: [ex(1, 5)] }); } };
  g4(rc, se([ex(1, 5)], 0), NOW);
  ok(calls.indexOf('spatial') > calls.indexOf('saved:travel-memory.json') && calls.indexOf('spatial') > calls.indexOf('saved:memory.json'), `G4 reads the save times before the files (${calls.join(' ')})`);
  ok(dn.kinds.H8 === 1 && dn.ahead_ages?.[0] === 77 && dn.saved.travel === NOW - 90 && up.mismatch === 1 && !up.kinds.H8 && fe.file_never_saved === 1 && !fe.kinds.H8,
    `G4 H8: the database newer — H8 (age 77 s kept); the file newer — a mismatch; after the game — file_never_saved (${JSON.stringify([dn, up, fe])})`);
}
// B13 세 번째 실기 (HEAD 2026-11-25): a chest both have, its contents changed in the database after memory.json's last save (round 4:
// chest|100|-32,30 and -87,55 opened 1~24 s after the save, 10 decisions) — db_ahead_changed; opened before the save and still
// different — a mismatch; the file's look newer — a mismatch; after the game — file_never_saved
{
  const { g4 } = await import('../memsql-read.mjs');
  const NOW = 2000000000, SAVED = NOW - 10;
  const sp = (o) => ({ stations: [], ores: [], chests: [], farm: [], water: [], exits: [], avoid: [], finds: [], noDamage: [], seen: new Set(), findsKept: false, ...o });
  // (fix3-review 중요-1: the database store also gives when each field was set — DbStore.changeTimes: opened = the contents look, slots
  // the look that gave them when it is the contents one, placed the newest placing)
  const st = (s, saved = SAVED) => ({ member: 'gemini', spatial: () => s, heard: () => { throw new Error('off'); }, exitTimes: () => new Map(), cellTimes: () => new Map(), goneTimes: () => new Map(), savedAt: (n) => (n === 'memory.json' ? saved : 0),
    changeTimes: () => new Map((s.chests || []).map((c) => [`chest|${c.id}|${c.x},${c.y}`, c._at || { opened: c.opened, slots: c.opened, placed: null }])) });
  const chest = (opened, items, seen = opened, extra = {}) => ({ kind: 'chest', id: 100, key: 'o:100', x: -32, y: 30, seen, placed: false, opened, slots: 10, free: 10 - items.length, items, ...extra });
  const clean = (o) => { const { _at, ...x } = o; return x; };
  const g4c = (a, b, opts) => g4({ ...st(a), spatial: () => ({ ...a, chests: a.chests.map(clean) }) }, { ...st(b), spatial: () => ({ ...b, chests: b.chests.map(clean) }) }, NOW, opts);
  const fileC = sp({ chests: [chest(NOW - 60, [{ key: 'o:1610', n: 5 }])] });
  const after = g4c(fileC, sp({ chests: [chest(NOW - 2, [{ key: 'o:1610', n: 2 }])] }));
  const before = g4c(fileC, sp({ chests: [chest(NOW - 30, [{ key: 'o:1610', n: 2 }])] }));
  const fileNewer = g4c(sp({ chests: [chest(NOW - 2, [{ key: 'o:1610', n: 5 }])] }), sp({ chests: [chest(NOW - 30, [{ key: 'o:1610', n: 2 }])] }));
  const fin = g4c(fileC, sp({ chests: [chest(NOW - 2, [{ key: 'o:1610', n: 2 }])] }), { final: true });
  ok(after.db_ahead_changed === 1 && !after.mismatch && after.ahead_ages?.[0] === 2 && before.mismatch === 1 && /chests chest|100|-32,30 differs/.test(before.first) && fileNewer.mismatch === 1 && fin.file_never_saved === 1 && !fin.mismatch && !fin.db_ahead,
    `G4 chest contents: changed after memory.json's save — db_ahead_changed; before it — a mismatch; the file newer — a mismatch; final — file_never_saved (${JSON.stringify([after, before, fileNewer, fin])})`);
  // fix3-review 중요-1: opened before the save (30 s), only seen after it (2 s) and the contents differ — a mismatch (the newer seen is no change)
  const seenOnly = g4c(fileC, sp({ chests: [chest(NOW - 30, [{ key: 'o:1610', n: 2 }], NOW - 2)] }));
  // the reviewer's p4 tampering: slots / free wrong on the last presence look (no contents look gave them: no change time), seen after the save
  const tamper = (opts) => g4c(sp({ chests: [chest(NOW - 60, [{ key: 'o:1610', n: 5 }])] }), sp({ chests: [chest(NOW - 60, [{ key: 'o:1610', n: 5 }], NOW - 2, { slots: 99, free: 99, _at: { opened: NOW - 60, slots: null, placed: null } })] }), opts);
  const ts = tamper(), tf = tamper({ final: true });
  // a placing time after the save: db_ahead; the same with a placing before the save: a mismatch; a database time in the future: a mismatch
  const pl = (t) => g4c(sp({ chests: [chest(NOW - 60, [])] }), sp({ chests: [chest(NOW - 60, [], NOW - 1, { placed: true, _at: { opened: NOW - 60, slots: NOW - 60, placed: t } })] }));
  const pA = pl(NOW - 3), pB = pl(NOW - 40), fut = g4c(fileC, sp({ chests: [chest(NOW + 999, [{ key: 'o:1610', n: 2 }])] }));
  ok(seenOnly.mismatch === 1 && !seenOnly.db_ahead && ts.mismatch === 1 && !ts.db_ahead && tf.mismatch === 1 && !tf.file_never_saved && pA.db_ahead_changed === 1 && !pA.mismatch && pB.mismatch === 1 && fut.mismatch === 1 && fut.future === 1,
    `G4 by the event that made the difference: opened before the save and only seen after — a mismatch; slots tampered on a presence look — a mismatch in shadow and final; placed after the save — db_ahead, before — a mismatch; a future time — a mismatch (${JSON.stringify([seenOnly, ts, tf, pA, pB, fut])})`);
  // B13 다섯 번째 실기 (fix4 검수 사소): slots / free given by an opening count only when that opening is newer than the file's opened
  const sl = (fileOpened, dbOpen) => g4c(sp({ chests: [chest(fileOpened, [{ key: 'o:1610', n: 5 }])] }), sp({ chests: [chest(fileOpened, [{ key: 'o:1610', n: 5 }], NOW - 1, { free: 3, _at: { opened: dbOpen, slots: dbOpen, placed: null } })] }));
  const slNew = sl(NOW - 60, NOW - 2), slSame = sl(NOW - 2, NOW - 2);
  // a find's size: changed by a look after the save — db_ahead; before it — a mismatch
  const fd = (w, sized) => ({ kind: 'find', id: 5501, key: 'o:5501', x: 4, y: 4, w, h: 1, first: NOW - 100, seen: NOW - 1, placed: false, _at: { first: NOW - 100, size: sized } });
  const sf = (sized) => { const A = sp({ finds: [fd(1, null)] }), B = sp({ finds: [fd(2, sized)] }); const st2 = (x) => ({ ...st(x), spatial: () => ({ ...x, finds: x.finds.map(clean) }), changeTimes: () => new Map(x.finds.map((f) => [`find|${f.id}|${f.x},${f.y}`, f._at])) }); return g4(st2(A), st2(B), NOW); };
  const szA = sf(NOW - 2), szB = sf(NOW - 30);
  ok(slNew.db_ahead_changed === 1 && !slNew.mismatch && slSame.mismatch === 1 && szA.db_ahead_changed === 1 && !szA.mismatch && szB.mismatch === 1,
    `G4: slots / free of an opening newer than the file's opened — db_ahead, of one not newer — a mismatch; a find's size changed after the save — db_ahead, before — a mismatch (${JSON.stringify([slNew, slSame, szA, szB])})`);
}
// B13 네 번째 실기 (gemini rep4·44·45·46, G4 chests differs): a chest just opened — its last look IS the contents look, which gave slots / free
// too — opened after memory.json's last save with free changed: the real readDb gives the slots their opening's time, so G4 says
// db_ahead_changed (before: the slots of the last look had no change time — a mismatch)
{
  const { g4 } = await import('../memsql-read.mjs');
  const { context } = await import('../memory.mjs');
  const { readDb, DbStore } = await import('../memstore-db.mjs');
  const NOWS = Math.floor(Date.now() / 1000);
  resetDb((w) => {
    const c = w.prepare("SELECT c.entity_id AS e, c.contents_oid AS co FROM v_chest_current c WHERE c.member_id = 'claude' AND c.contents_oid IS NOT NULL ORDER BY c.occupancy_key LIMIT 1").get();
    const o = w.prepare('SELECT * FROM observations WHERE observation_id = ?').get(c.co);
    const seq = w.prepare('SELECT MAX(committed_sequence) AS s FROM write_batches').get().s;
    w.prepare(`INSERT INTO observations(member_id, entity_id, aspect, evidence_event, observed_utc, complete, via, coord_sys, x, y, occupancy_key, identity, alt_of, committed_sequence, slots, free)
      VALUES(?, ?, 'contents', ?, ?, 1, 'opened', o_cs, ?, ?, ?, 'session', NULL, ?, ?, ?)`.replace('o_cs', "'world'")).run(o.member_id, c.e, o.evidence_event, NOWS - 1, o.x, o.y, o.occupancy_key, seq, o.slots ?? 18, (o.free ?? 2) + 1);
    const no = w.prepare('SELECT MAX(observation_id) AS id FROM observations').get().id;
    w.prepare('INSERT INTO observation_items(observation_id, slot, kind_entity, amount) SELECT ?, slot, kind_entity, amount FROM observation_items WHERE observation_id = ?').run(no, c.co);
  });
  const mj = path.join(root, world, 'claude', 'memory.json'), st0 = fs.statSync(mj);
  fs.utimesSync(mj, st0.atime, new Date((NOWS - 10) * 1000));   // memory.json saved 10 s before the opening
  try {
    const saved = { ...LINKS }; LINKS.spatial = LINKS.text = LINKS.heard = true;
    try {
      const fc = context({ root, world, member: 'claude', game, tile: [3, 4] });
      const r = readDb({ file: dbFile, world, member: 'claude', game, joinEnd: true });
      const G = g4(fc.store, new DbStore(r, fc.store.state));
      const chestDiff = /^chests .* differs/.test(G.first || '');
      ok(G.db_ahead_changed >= 1 && !chestDiff, `G4: a chest opened after memory.json's save (the opening also its last look, free changed) — db_ahead_changed, no 'differs' (${JSON.stringify({ m: G.mismatch, first: G.first, ch: G.db_ahead_changed })})`);
    } finally { Object.assign(LINKS, saved); }
  } finally { fs.utimesSync(mj, st0.atime, st0.mtime); _dropCaches(); }
}
// B13 재실기 R2 고침 4 → 기억DB 빠르게 (2026-11-26): the current station / chest views are not read at all any more — the projections
// are kept in the row cache and read on (memstore-db.mjs readProj; memdb-fast.test: the same reads as b0846289, read for read)
{
  // (fix2-review: the queries readDb really runs — caught as they run — not a made-up one)
  const { readDb } = await import('../memstore-db.mjs');
  resetDb();
  const seen = [];
  const { StatementSync } = await import('node:sqlite');
  const all0 = StatementSync.prototype.all;
  StatementSync.prototype.all = function (...a) { if (/v_(station|chest)_(current|obs)|v_chest_alternatives/.test(this.sourceSQL)) seen.push({ sql: this.sourceSQL, args: a }); return all0.apply(this, a); };
  let r1;
  try { r1 = readDb({ file: dbFile, world, member: 'claude', game, joinEnd: true }); } finally { StatementSync.prototype.all = all0; }
  ok(r1.ok && seen.length === 0 && r1.spatial.chests.length > 0, `readDb reads no current view (v_station_current, v_chest_current, v_*_obs, v_chest_alternatives): ${seen.length} queries, ${r1.spatial?.chests.length} chests`);
  // fix3-review 사소-3: a chest's other-instance contents (alt) = the old view's — a tile with a second chest instance seen with
  // contents after the first, read on from the kept projection, against the reads of b0846289 (fixtures/dbfast)
  const w = new DatabaseSync(dbFile);
  try {
    w.exec('PRAGMA foreign_keys = OFF');
    const seq = w.prepare('SELECT committed_sequence AS s FROM database_meta').get().s + 1;
    w.prepare(`INSERT INTO write_batches(batch_uuid, producer_epoch, source_seq, input_hash, committed_sequence, member_id, kind, records, status, committed_utc) VALUES('alt-test', 'alt', 1, 'h', ?, 'claude', 'records', 1, 'applied', 1)`).run(seq);
    w.exec(`INSERT INTO entities(kind, scope, source_id, created_sequence) VALUES('chest', 'world', 'alt-test', 1)`);
    const ne = w.prepare("SELECT entity_id FROM entities WHERE source_id = 'alt-test'").get().entity_id;
    // (a chest whose instance was never opened: the other instance's contents, then the chest seen again — its contents unconfirmed)
    const o = w.prepare(`SELECT o.* FROM observations o JOIN entities e ON e.entity_id = o.entity_id WHERE e.kind = 'chest' AND o.member_id = 'claude' AND o.aspect = 'presence'
      AND NOT EXISTS(SELECT 1 FROM observations c WHERE c.entity_id = o.entity_id AND c.aspect = 'contents') ORDER BY o.observation_id DESC LIMIT 1`).get();
    const ins = w.prepare(`INSERT INTO observations(member_id, entity_id, aspect, evidence_event, observed_utc, complete, via, coord_sys, x, y, occupancy_key, identity, alt_of, slots, free, committed_sequence)
      VALUES(?, ?, ?, ?, ?, 1, 'live', 'world', ?, ?, ?, ?, NULL, 18, 4, ?)`);
    const no = ins.run(o.member_id, ne, 'contents', o.evidence_event, o.observed_utc + 1, o.x, o.y, o.occupancy_key, 'unconfirmed', seq).lastInsertRowid;
    w.prepare('INSERT INTO observation_items(observation_id, slot, kind_entity, amount) SELECT ?, slot, kind_entity, amount FROM observation_items ORDER BY observation_id LIMIT 2').run(no);
    ins.run(o.member_id, o.entity_id, 'presence', o.evidence_event, o.observed_utc + 2, o.x, o.y, o.occupancy_key, 'stable', seq);
    w.prepare('UPDATE database_meta SET committed_sequence = ? WHERE id = 1').run(seq);
  } finally { w.close(); }
  const OLD = await import('./fixtures/dbfast/memstore-db-b0846289.mjs');
  OLD._dropCaches();
  const r2 = readDb({ file: dbFile, world, member: 'claude', game, joinEnd: true }), o2 = OLD.readDb({ file: dbFile, world, member: 'claude', game, joinEnd: true });
  const chests = (r) => JSON.stringify(r.spatial.chests);
  ok(r2.ok && chests(r2) === chests(o2) && r2.spatial.chests.some((c) => c.unconfirmed) && JSON.stringify(r2.points) === JSON.stringify(o2.points),
    `the chests read on with another instance's contents on a tile = b0846289's (${r2.spatial?.chests.length} chests, unconfirmed ${r2.spatial?.chests.filter((c) => c.unconfirmed).length})`);
  _dropCaches();
}
// fix2-review 중요-1: the final shadow (read.final, after the game ended) is marked on the line, and its G4 keeps the files' saves
{
  resetDb(); mode = 'shadow'; memRead.final = true;
  try { await decide(); } finally { memRead.final = false; }
  const c = readLog().at(-1).cmp;
  ok(c?.final === true && c.g4?.saved?.mem > 0 && c.g3?.saved?.mem > 0 && !c.mismatch, `final shadow: cmp.final, the files' last saves on G3 / G4 (${JSON.stringify({ final: c?.final, g3: c?.g3?.saved, g4: c?.g4?.saved, m: c?.mismatch, nev: c?.file_never_saved })})`);
  mode = 'on';
}
// a rejected world talk batch since the attach: a hole, as the heard lines are read
resetDb((w) => w.exec(`INSERT INTO write_batches(batch_uuid, producer_epoch, source_seq, input_hash, committed_sequence, member_id, kind, records, status, reason, committed_utc) VALUES('rejected-utt', 'x', 1, 'h', 5000, NULL, 'utterance', 1, 'rejected', 'test', 1)`));
const rs1 = await decide();
L = readLog().at(-1);
const lastKeys = (o) => Object.keys(o).slice(-2).join(',');
ok(rs1.line.mem_src === 'file:rejected' && L.fallback === 'rejected@5000' && L.n.rejected_shared === 1 && L.new_holes?.some((h) => h.shared && h.accept === `${L.boundary.generation} claude rejected seq 5000`),
  `rejected_shared (LINKS.heard on): file:rejected (log fallback rejected@5000), the accept line given (${rs1.line.mem_src} ${L.fallback})`);
ok(rs1.out.memdb_note?.startsWith('[기억] Claude: 기억 DB를 못 읽어 파일 기억으로 답함(기억 DB가 기록 묶음을 거부함: seq 5000 (utterance, shared))') && lastKeys(rs1.out) === 'memdb_note,recall_summary',
  `B10: memdb_note on the change, just before recall_summary ("${rs1.out.memdb_note}")`);
resetDb();
const rs2 = await decide();
ok(rs2.line.mem_src === 'db', `rejected_shared: without the batch the database again (${rs2.line.mem_src})`);
ok(rs2.out.memdb_note === '[기억] Claude: 기억 DB 읽기 돌아옴' && !('memdb_note' in sh.out) && !('memdb_note' in on1.out) && !('memdb_note' in off.out), 'B10: "기억 DB 읽기 돌아옴" on the way back; never in off or shadow, nor while it stays db');
// pre_line: a heard row from before schema 5 (no line_json) — the decision from the files
resetDb((w) => w.exec(`UPDATE utterances SET line_json = NULL WHERE utterance_id IN (SELECT utterance_id FROM utterance_audience WHERE member_id = 'claude' LIMIT 1)`));
frontOn = true;
// review 사소-3: a note whose reply the mod never got (it closed the connection) goes with the next decision, once
const ab1 = await decide(plan, { aborted: () => true }), ab2 = await decide(), ab3 = await decide();
L = readLog().at(-1);
ok(ab1.line.mem_src === 'file:pre_line' && L.fallback === 'pre_line' && L.n.pre_line === 1, `pre_line (LINKS.heard on): file:pre_line (${ab1.line.mem_src}, pre_line ${L.n.pre_line})`);
ok(ab1.out.memdb_note && /스키마 5 전의 들은 말 기록/.test(ab1.out.memdb_note) && ab2.out.memdb_note === ab1.out.memdb_note && !('memdb_note' in ab3.out),
  `B10: the note of a decision whose connection closed rides on the next one, once ("${ab2.out.memdb_note}")`);
// chatinc (memsql 읽기 기본 켬 준비 2.6, T6): the member's last talk part has not read chat.jsonl to its end yet (cursor.done false:
// the first read of a long file, in chunks) — the LINKS.heard decision from the files (talk_pending); done: the database again
const talkEv = (done) => (w) => w.exec(`UPDATE events SET payload_json = json_set(payload_json, '$.part', 'talk', '$.cursor', json('{"from":0,"bytes":4096,"line":10,"to":50000,"done":${done}}'))
  WHERE event_id = (SELECT event_id FROM events WHERE member_id = 'claude' AND kind = 'state_snapshot' ORDER BY event_id DESC LIMIT 1)`);
resetDb(talkEv(false));
frontOn = true;
const tp1 = await decide();
{ // review-chatinc 사소-1: while pending the heard lines are not read at all (each chunk would make them read again from the start)
  const { readDb, DbStore } = await import('../memstore-db.mjs');
  _dropCaches();
  const r = readDb({ file: dbFile, world, member: 'claude', game, joinEnd: true, links: { heard: true, spatial: false, nearby: false } });
  let why = ''; try { new DbStore(r, {}).heard(); } catch (e) { why = String(e.message); }
  ok(r.ok && r.talkPending === '4096/50000' && r.heard === null && r.cache.utt === undefined && /talk part still putting/.test(why),
    `talk_pending: readDb reads no heard line (heard ${r.heard}, the cache untouched), DbStore.heard() says why (${why})`);
}
L = readLog().at(-1);
// (사용자 결정 2026-11-26: a first-start state is told in the chat at once like any fallback, and so is "돌아옴" after it)
ok(tp1.line.mem_src === 'file:talk_pending' && L.fallback === 'talk_pending' && L.detail === '4096/50000 bytes' && tp1.out.memdb_note === '[기억] Claude: 기억 DB를 못 읽어 파일 기억으로 답함(기억 DB가 옛 대화를 아직 넣는 중: 4096/50000 bytes)' && tp1.said.some((s) => /files fallback \(talk_pending: 4096\/50000 bytes\)/.test(s)),
  `talk_pending (LINKS.heard on): file:talk_pending, said on the console, in the log and in the chat ("${tp1.out.memdb_note}")`);
resetDb(talkEv(true));
const tp2 = await decide();
ok(tp2.line.mem_src === 'db' && !readLog().at(-1).fallback && tp2.out.memdb_note === '[기억] Claude: 기억 DB 읽기 돌아옴' && tp2.said.some((s) => /back to db/.test(s)), `talk part done (LINKS.heard on): db again, "back to db" on the console and "돌아옴" in the chat (${tp2.line.mem_src}, "${tp2.out.memdb_note}")`);
resetDb();
await decide();
LINKS.spatial = LINKS.text = LINKS.heard = false;

// ---- stale: a line the database does not have
fs.appendFileSync(evFile, JSON.stringify({ id: 33, sess: 's2', t: 1795304000, play: 700, world, char: 'claude', kind: 'fight', run: null, ents: [], src: 'game', d: { secs: 1, enemies: { Slime: 1 } } }) + '\n');
const t0 = Date.now(), st = await decide(), waited = Date.now() - t0;
L = readLog().at(-1);
ok(st.line.mem_src === 'file:stale' && L.fallback === 'stale' && L.checks.waited_ms === 1000 && L.checks.F === 33 && L.checks.D === 32 && waited >= 1000, `stale: D ${L.checks.D} < F ${L.checks.F}, read again for 1 s in all (${waited} ms), that decision from the files`);
ok(st.said.some((s) => /files fallback \(stale/.test(s)) && st.out.memdb_note === '[기억] Claude: 기억 DB를 못 읽어 파일 기억으로 답함(기억 DB가 뒤처짐: 1개)', `stale: said, and the note (${st.out.memdb_note})`);
// review 사소-2: the same D stale again — the writer has stopped: no waiting, the files at once
const t1 = Date.now(), stb = await decide(), waitedB = Date.now() - t1;
ok(stb.line.mem_src === 'file:stale' && readLog().at(-1).checks.waited_ms === 0 && waitedB < 500 && !('memdb_note' in stb.out), `stale at the same D again: no wait (${waitedB} ms), still the files, nothing said again`);
fs.writeFileSync(evFile, evText);
const st2 = await decide();
ok(st2.line.mem_src === 'db', 'stale: the line gone (the files again as the database), back to db');

// ---- gap, accepted
const db1 = (w, sql) => w.exec(sql);
const evRow = (id) => `(SELECT event_id FROM events WHERE member_id = 'claude' AND source = 'exp' AND source_event_id = ${id})`;
resetDb((w) => { db1(w, `DELETE FROM event_entities WHERE event_id = ${evRow(27)}; DELETE FROM event_places WHERE event_id = ${evRow(27)}; DELETE FROM events WHERE event_id = ${evRow(27)}`); });
const gp = await decide();
L = readLog().at(-1);
const gen = L.boundary?.generation;
ok(gp.line.mem_src === 'file:gap' && L.fallback === 'gap@27' && L.new_holes?.some((h) => h.kind === 'gap' && h.a === 27 && h.accept === `${gen} claude gap id 27`), `gap: id 27 missing — incomplete:gap@27, the hole logged once with its accept line (${JSON.stringify(L.new_holes)})`);
const gp2 = await decide();
ok(gp2.line.mem_src === 'file:gap' && !readLog().at(-1).new_holes && !gp2.said.length && !('memdb_note' in gp2.out), 'gap: the next decision too, the hole not logged again, nothing said again');
ok(gp.out.memdb_note === `[기억] Claude: 기억 DB를 못 읽어 파일 기억으로 답함(기억 DB 기록에 빠진 곳이 있음: id 27) — 이 구멍을 받아들이려면 logs\\memsql-gap-accept에 한 줄: ${gen} claude gap id 27`, `B10: the gap's note gives the line to copy (${gp.out.memdb_note})`);
fs.writeFileSync(path.join(logs, 'memsql-gap-accept'), `# accepted holes\n${gen} claude gap id 27\n`);
const gp3 = await decide();
ok(gp3.line.mem_src === 'db' && readLog().at(-1).checks.holes.some((h) => h.a === 27 && h.accepted), 'gap: the line in logs/memsql-gap-accept — back to db');
fs.writeFileSync(path.join(logs, 'memsql-gap-accept'), `${gen} gpt gap id 27\nother-generation claude gap id 27\n${gen} claude gap id 26..26\n`);
const gp4 = await decide();
ok(gp4.line.mem_src === 'file:gap', 'gap: another member, generation or range does not accept it');
fs.rmSync(path.join(logs, 'memsql-gap-accept'));

// ---- exp_backfill auto-recovery: warm cache rebuilds in source_event_id order, cold read aligns, older backfilled avoid_clear does not clobber newer avoid_set
{
  const { readDb } = await import('../memstore-db.mjs');
  resetDb((w) => {
    const row27 = w.prepare("SELECT * FROM events WHERE member_id = 'claude' AND source = 'exp' AND source_event_id = 27").get();
    if (!row27) throw new Error('missing test event 27');
    w.exec(`DELETE FROM event_entities WHERE event_id = ${row27.event_id}; DELETE FROM event_places WHERE event_id = ${row27.event_id}; DELETE FROM events WHERE event_id = ${row27.event_id}`);
  });
  const bfGap = await decide();
  const rebBefore = readLog().at(-1).n.rebuilds;
  ok(bfGap.line.mem_src === 'file:gap' && readLog().at(-1).fallback === 'gap@27', `exp_backfill: gap@27 triggers file:gap before backfill (${bfGap.line.mem_src})`);
  // Copy event 27 (with its event_entities / event_places) back from pristine at a newer committed_sequence + add exp_backfill marker
  const pDb = new DatabaseSync(pristine, { readOnly: true });
  const wDb = new DatabaseSync(dbFile);
  try {
    wDb.exec('PRAGMA foreign_keys = OFF');
    const r27 = pDb.prepare("SELECT * FROM events WHERE member_id = 'claude' AND source = 'exp' AND source_event_id = 27").get();
    const ee27 = pDb.prepare('SELECT ord, entity_id, role FROM event_entities WHERE event_id = ?').all(r27.event_id);
    const ep27 = pDb.prepare('SELECT member_id, coord_sys, x, y, tile_how, cx, cy, cell_how FROM event_places WHERE event_id = ?').get(r27.event_id);
    const nextSeq = wDb.prepare('SELECT committed_sequence AS s FROM database_meta WHERE id = 1').get().s + 1;
    const newEvId = Number(wDb.prepare(`INSERT INTO events(scope, member_id, session_id, source, source_event_id, kind, actor, run_id, src, occurred_utc, known_utc, play, committed_sequence, payload_schema, payload_json)
      VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)`).run(r27.scope, r27.member_id, r27.session_id, r27.source, r27.source_event_id, r27.kind, r27.actor, r27.run_id, r27.src, r27.occurred_utc, r27.known_utc, r27.play, nextSeq, r27.payload_schema, r27.payload_json).lastInsertRowid);
    for (const x of ee27) wDb.prepare('INSERT INTO event_entities(event_id, ord, entity_id, role) VALUES(?,?,?,?)').run(newEvId, x.ord, x.entity_id, x.role);
    if (ep27) wDb.prepare('INSERT INTO event_places(event_id, member_id, coord_sys, x, y, tile_how, cx, cy, cell_how, committed_sequence) VALUES(?,?,?,?,?,?,?,?,?,?)').run(newEvId, ep27.member_id, ep27.coord_sys, ep27.x, ep27.y, ep27.tile_how, ep27.cx, ep27.cy, ep27.cell_how, nextSeq);
    wDb.prepare(`INSERT INTO events(scope, member_id, session_id, source, source_event_id, kind, actor, run_id, src, occurred_utc, known_utc, play, committed_sequence, payload_schema, payload_json)
      VALUES('member','claude',NULL,'mem',NULL,'state_snapshot',NULL,NULL,'game',?,?,NULL,?,'mem.snapshot/1','{"part":"exp_backfill","filled":1,"min_id":27,"max_id":27,"done":true}')`).run(r27.occurred_utc + 100, r27.occurred_utc + 100, nextSeq);
    wDb.prepare(`INSERT INTO write_batches(batch_uuid, producer_epoch, source_seq, input_hash, committed_sequence, member_id, kind, records, status, committed_utc)
      VALUES('bf-test-27', 'bf', 1, 'h', ?, 'claude', 'exp_backfill', 1, 'applied', ?)`).run(nextSeq, r27.occurred_utc + 100);
    wDb.prepare('UPDATE database_meta SET committed_sequence = ? WHERE id = 1').run(nextSeq);
  } finally { pDb.close(); wDb.close(); }
  // Warm cache: detects exp_backfill, rebuilds in source_event_id order, returns to db with 0 g1 mismatch
  compare = true;
  const bfWarm = await decide();
  const Lwarm = readLog().at(-1);
  ok(bfWarm.line.mem_src === 'db' && !Lwarm.fallback && Lwarm.n.rebuilds === rebBefore + 1 && Lwarm.cmp?.g1?.mismatch === 0 && Lwarm.cmp?.g1?.common === Lwarm.n.files_ev,
    `exp_backfill warm cache: auto-rebuilt in source_event_id order, back to db with g1 mismatch 0 (${bfWarm.line.mem_src}, rebuilds ${rebBefore}->${Lwarm.n.rebuilds}, g1=${JSON.stringify(Lwarm.cmp?.g1)})`);
  // Cold cache: reads in source_event_id order with 0 g1 mismatch
  _dropCaches();
  const bfCold = await decide();
  const Lcold = readLog().at(-1);
  ok(bfCold.line.mem_src === 'db' && !Lcold.fallback && Lcold.cmp?.g1?.mismatch === 0,
    `exp_backfill cold cache: reads in source_event_id order, src=db, g1 mismatch 0 (${bfCold.line.mem_src})`);
  compare = false;
  // Backfilled older avoid_clear (higher event_id, lower occurred_utc, valid source_event_id) must NOT override newer avoid_set in readSpatial (MS-C5)
  // AND same-second exp avoid_clear after mem snapshot:true avoid_set MUST clear that zone (MS-C4)
  const zDb = new DatabaseSync(dbFile);
  try {
    zDb.exec('PRAGMA foreign_keys = OFF');
    const zEnt = zDb.prepare("SELECT entity_id FROM entities WHERE kind = 'avoid_zone' AND scope = 'member:claude' AND source_id = 'tile:20,20'").get();
    ok(!!zEnt, 'exp_backfill avoid order: target avoid_zone tile:20,20 exists');
    _dropCaches();
    const rBefore = readDb({ file: dbFile, world, member: 'claude', game, joinEnd: true });
    ok(rBefore.ok && rBefore.spatial.avoid.some((a) => a.x === 20 && a.y === 20),
      `exp_backfill avoid order: tile:20,20 present before test (${JSON.stringify(rBefore.spatial?.avoid)})`);
    const latest = zDb.prepare("SELECT e.occurred_utc, e.payload_json FROM event_entities ee JOIN events e ON e.event_id = ee.event_id WHERE ee.entity_id = ? AND ee.role = 'zone' AND e.member_id = 'claude' ORDER BY e.event_id DESC LIMIT 1").get(zEnt.entity_id);
    const nextSeq = zDb.prepare('SELECT committed_sequence AS s FROM database_meta WHERE id = 1').get().s + 1;
    const oldClrId = Number(zDb.prepare(`INSERT INTO events(scope, member_id, session_id, source, source_event_id, kind, src, occurred_utc, known_utc, committed_sequence, payload_schema, payload_json)
      VALUES('member','claude','s0','exp',1,'avoid_clear','llm',?,?,?,'exp.d/1',?)`).run((latest?.occurred_utc || 1000) - 500, (latest?.occurred_utc || 1000) - 500, nextSeq, latest?.payload_json || '{}').lastInsertRowid);
    zDb.prepare("INSERT INTO event_entities(event_id, ord, entity_id, role) VALUES(?, 0, ?, 'zone')").run(oldClrId, zEnt.entity_id);
    zDb.prepare('UPDATE database_meta SET committed_sequence = ? WHERE id = 1').run(nextSeq);
    _dropCaches();
    const rz = readDb({ file: dbFile, world, member: 'claude', game, joinEnd: true });
    ok(rz.ok && rz.spatial.avoid.some((a) => a.x === 20 && a.y === 20),
      `exp_backfill avoid order: older backfilled avoid_clear does not clear newer tile:20,20 avoid_set (${JSON.stringify(rz.spatial?.avoid)})`);
    // MS-C4: same-second mem snapshot avoid_set followed by exp avoid_clear clears the zone
    const sameUtc = (latest?.occurred_utc || 1000) + 100;
    const seq2 = nextSeq + 1;
    const snapSetId = Number(zDb.prepare(`INSERT INTO events(scope, member_id, session_id, source, source_event_id, kind, src, occurred_utc, known_utc, committed_sequence, payload_schema, payload_json)
      VALUES('member','claude',NULL,'mem',NULL,'avoid_set','game',?,?,?,'exp.d/1','{"at":"tile:20,20","tile":[20,20],"r":6,"why":"expired","set":100,"snapshot":true}')`).run(sameUtc, sameUtc, seq2).lastInsertRowid);
    zDb.prepare("INSERT INTO event_entities(event_id, ord, entity_id, role) VALUES(?, 0, ?, 'zone')").run(snapSetId, zEnt.entity_id);
    const sameClrId = Number(zDb.prepare(`INSERT INTO events(scope, member_id, session_id, source, source_event_id, kind, src, occurred_utc, known_utc, committed_sequence, payload_schema, payload_json)
      VALUES('member','claude','s2','exp',999,'avoid_clear','llm',?,?,?,'exp.d/1','{"at":"tile:20,20"}')`).run(sameUtc, sameUtc, seq2).lastInsertRowid);
    zDb.prepare("INSERT INTO event_entities(event_id, ord, entity_id, role) VALUES(?, 0, ?, 'zone')").run(sameClrId, zEnt.entity_id);
    zDb.prepare('UPDATE database_meta SET committed_sequence = ? WHERE id = 1').run(seq2);
    _dropCaches();
    const rzClr = readDb({ file: dbFile, world, member: 'claude', game, joinEnd: true });
    ok(rzClr.ok && !rzClr.spatial.avoid.some((a) => a.x === 20 && a.y === 20),
      `MS-C4 same-second snapshot avoid_set + exp avoid_clear clears tile:20,20 (${JSON.stringify(rzClr.spatial?.avoid)})`);
  } finally { zDb.close(); }

  // MS-C6: chunked CellsSync in progress (travel_cells done=false) falls back to file:cells_pending when LINKS.spatial is on, until done=true
  resetDb((w) => {
    const seq = w.prepare('SELECT committed_sequence AS s FROM database_meta WHERE id = 1').get().s + 1;
    w.prepare(`INSERT INTO events(scope, member_id, session_id, source, source_event_id, kind, src, occurred_utc, known_utc, committed_sequence, payload_schema, payload_json)
      VALUES('member','claude',NULL,'mem',NULL,'state_snapshot','game',9999,9999,?,'mem.snapshot/1','{"part":"travel_cells","offset":0,"next":50,"total":130,"done":false,"written":{"cells":50}}')`).run(seq);
    w.prepare('UPDATE database_meta SET committed_sequence = ? WHERE id = 1').run(seq);
  });
  frontOn = true;
  const cpMid = await decide();
  const LcpMid = readLog().at(-1);
  ok(cpMid.line.mem_src === 'file:cells_pending' && LcpMid.fallback === 'cells_pending' && LcpMid.detail === '50/130 cells' && String(cpMid.out.memdb_note || '').includes('탐색한 지도'),
    `MS-C6 cells_pending (LINKS.spatial on): travel_cells done=false triggers file:cells_pending (${cpMid.line.mem_src}, note=${cpMid.out.memdb_note})`);
  const cpDb = new DatabaseSync(dbFile);
  try {
    cpDb.exec(`INSERT INTO events(scope, member_id, session_id, source, source_event_id, kind, src, occurred_utc, known_utc, committed_sequence, payload_schema, payload_json)
      VALUES('member','claude',NULL,'mem',NULL,'state_snapshot','game',10000,10000,(SELECT committed_sequence + 1 FROM database_meta),'mem.snapshot/1','{"part":"travel_cells","offset":50,"next":130,"total":130,"done":true,"written":{"cells":80}}');
      UPDATE database_meta SET committed_sequence = committed_sequence + 1`);
  } finally { cpDb.close(); }
  const cpDone = await decide();
  ok(cpDone.line.mem_src === 'db' && cpDone.out.memdb_note === '[기억] Claude: 기억 DB 읽기 돌아옴',
    `MS-C6 cells_pending resolved: travel_cells done=true returns to db (${cpDone.line.mem_src}, note=${cpDone.out.memdb_note})`);
  frontOn = false;
  LINKS.spatial = LINKS.text = LINKS.heard = false;
}

// ---- the +2 exception (B1 review S4): the Load's unknown end (id 24, a goal_end of session s2 before its session_start) — excused
resetDb((w) => db1(w, `DELETE FROM event_entities WHERE event_id = ${evRow(24)}; DELETE FROM event_places WHERE event_id = ${evRow(24)}; DELETE FROM events WHERE event_id = ${evRow(24)}`));
const lc = await decide();
L = readLog().at(-1);
ok(lc.line.mem_src === 'db' && L.checks.holes.some((h) => h.a === 24 && h.excused === 'load_close'), `+2 onto a session_start, the missing line the Load's unknown end: excused (${JSON.stringify(L.checks.holes)})`);
// the join's session_end (23) and the Load's end (24) both missing: +3 — a hole
resetDb((w) => db1(w, `DELETE FROM events WHERE event_id IN (${evRow(23)}, ${evRow(24)})`));
const two = await decide();
ok(two.line.mem_src === 'file:gap' && readLog().at(-1).fallback === 'gap@23', 'two lines missing before a session_start: gap@23');
const { holeExcused } = await import('../memsql-read.mjs');
const fake1 = { index: { ev: [{ id: 5, kind: 'goal_end', sess: 'a' }, { id: 7, kind: 'goal_end', sess: 'b' }], held: [{ id: 6, kind: 'session_end', sess: 'a' }] } };
const fake2 = { index: { ev: [{ id: 6, kind: 'session_end', sess: 'a' }], held: [] } };   // the join-end switch on: session_end is a row
ok(holeExcused(fake2, { from: 6, to: 6, back: false, prev: { sid: 5 }, next: { sid: 7, kind: 'session_start', sess: 'b' } }) === '', 'holeExcused (review 중요-1): a session_end the file index keeps as a row (join-end on) is not excused');
const H = (from, next, extra = {}) => ({ from, to: from, back: false, prev: { sid: from - 1 }, next: { sid: from + 1, ...next }, ...extra });
ok(holeExcused(fake1, H(6, { kind: 'session_start', sess: 'b' })) === 'session_end' && holeExcused(fake1, H(7, { kind: 'session_start', sess: 'b' })) === 'load_close'
  && holeExcused(fake1, H(5, { kind: 'session_start', sess: 'b' })) === '' && holeExcused(fake1, H(6, { kind: 'goal_start', sess: 'b' })) === ''
  && holeExcused(fake1, H(9, { kind: 'session_start', sess: 'b' })) === '' && holeExcused(fake1, { ...H(6, { kind: 'session_start', sess: 'b' }), to: 7 }) === '',
  'holeExcused: the session_end or the new session\'s goal_end only — not another session\'s goal_end (a tail event, S4), not before another kind, not a line the file lacks, not two ids');

// ---- rejected, accepted
resetDb((w) => db1(w, `INSERT INTO write_batches(batch_uuid, producer_epoch, source_seq, input_hash, committed_sequence, member_id, kind, records, status, reason, committed_utc)
  VALUES('rej1', 'test', 999999, 'h', (SELECT committed_sequence + 1 FROM database_meta), 'claude', 'exp', 1, 'rejected', 'apply:19:test', 1); UPDATE database_meta SET committed_sequence = committed_sequence + 1`));
const rj = await decide();
L = readLog().at(-1);
const rseq = L.checks?.holes?.find((h) => h.kind === 'rejected')?.a;
ok(rj.line.mem_src === 'file:rejected' && L.fallback === `rejected@${rseq}`, `rejected: this member's rejected batch — incomplete:rejected@${rseq}`);
fs.writeFileSync(path.join(logs, 'memsql-gap-accept'), `${L.boundary.generation} claude rejected seq ${rseq - 1}..${rseq + 1}\n`);
ok((await decide()).line.mem_src === 'db', 'rejected: accepted by a seq range — back to db');
fs.rmSync(path.join(logs, 'memsql-gap-accept'));

// ---- schema 3, generation, missing, pre_b1
resetDb((w) => db1(w, 'UPDATE database_meta SET schema_version = 3'));
ok((await decide()).line.mem_src === 'file:schema', 'schema 3: file:schema (DbStore reads schema 6 only)');
resetDb((w) => db1(w, 'UPDATE database_meta SET schema_version = 4'));
ok((await decide()).line.mem_src === 'file:schema', 'B11: schema 4 (before line_json): file:schema');
resetDb((w) => db1(w, 'UPDATE database_meta SET schema_version = 5'));
ok((await decide()).line.mem_src === 'file:schema', 'B11 재검수: schema 5 (before file_line): file:schema');
resetDb();
ok((await decide()).line.mem_src === 'db', 'back to db');
{ const w = new DatabaseSync(dbFile); w.exec("PRAGMA foreign_keys = OFF; UPDATE database_meta SET generation_id = 'gen-2'"); w.close(); }
const g1 = await decide(), g2 = await decide();
ok(g1.line.mem_src === 'file:generation' && g2.line.mem_src === 'db' && readLog().at(-1).n.rebuilds === 2, 'generation changed: that decision from the files, the cache built again, the next one from the database');
for (const f of [dbFile, `${dbFile}-wal`, `${dbFile}-shm`]) fs.rmSync(f, { force: true });
const ms1 = await decide();
ok(ms1.line.mem_src === 'file:missing' && ms1.out.memdb_note?.startsWith('[기억] Claude: 기억 DB를 못 읽어 파일 기억으로 답함(기억 DB 파일이 없음') && !/[\\/]/.test(ms1.out.memdb_note) && ms1.said.some((s) => /files fallback \(missing/.test(s)) && readLog().at(-1).fallback === 'missing',
  `no database file: file:missing — on the console, in the log and in the chat, no path (사용자 결정 2026-11-26) ("${ms1.out.memdb_note}")`);
ok(g1.out.memdb_note?.includes('기억 DB가 새로 시작됨') && g2.out.memdb_note === '[기억] Claude: 기억 DB 읽기 돌아옴', `a trouble state (generation) is told in the chat and so is its way back (${g1.out.memdb_note} / ${g2.out.memdb_note})`);
{ const { noteDetail } = await import('../memsql-read.mjs');   // review memnote 사소-1: a missing file under folders with parentheses
  const m = noteDetail('missing', 'C:\\Users\\Kim (Home)\\AppData\\LocalLow\\Pugstorm\\Core Keeper\\AIPlayers\\1353\\memory.sqlite'), o = noteDetail('open', 'seq 5000 (utterance, shared)');
  ok(m === 'memory.sqlite' && o === 'seq 5000 (utterance, shared)', `a missing note names the file only, whatever its folders: ${JSON.stringify([m, o])}`); }
{ const { noPath } = await import('../memsql-read.mjs');
  const a = noPath('C:\\Users\\x y\\AppData\\LocalLow\\Pugstorm\\Core Keeper\\AIPlayers\\1353\\memory.sqlite'), b = noPath('cannot open /home/u/AIPlayers/w/memory.sqlite-wal: busy'), c = noPath('seq 5000 (utterance, shared)');
  ok(a === 'memory.sqlite' && b === 'cannot open memory.sqlite-wal: busy' && c === 'seq 5000 (utterance, shared)', `the chat note names the database file without its path (사소-1): ${JSON.stringify([a, b, c])}`); }
// memnote (사용자 결정 2026-11-26): the first-start states are told in the chat at once like any fallback, each on its change,
// and "돌아옴" follows each of them back to db
{
  const noteOf = (r) => r.out.memdb_note;
  resetDb();
  const mb = await decide();   // back from missing (ms1 above)
  resetDb((w) => db1(w, 'UPDATE database_meta SET ready = 0'));
  const nr1 = await decide(), nr2 = await decide();
  resetDb();
  const nrb = await decide();
  resetDb((w) => db1(w, "DELETE FROM members WHERE member_id = 'claude'"));
  const nm1 = await decide();
  resetDb();
  const nmb = await decide();
  const back = '[기억] Claude: 기억 DB 읽기 돌아옴', head = '[기억] Claude: 기억 DB를 못 읽어 파일 기억으로 답함(';
  ok(mb.line.mem_src === 'db' && noteOf(mb) === back, `missing → db: "돌아옴" in the chat (${mb.line.mem_src}, "${noteOf(mb)}")`);
  ok(nr1.line.mem_src === 'file:not_ready' && noteOf(nr1) === `${head}기억 DB가 아직 준비되지 않음)` && !('memdb_note' in nr2.out) && nrb.line.mem_src === 'db' && noteOf(nrb) === back,
    `not_ready: told in the chat on the change ("${noteOf(nr1)}"), not again while it stays (${nr2.line.mem_src}), "돌아옴" on the way back`);
  ok(nm1.line.mem_src === 'file:no_member' && noteOf(nm1) === `${head}기억 DB에 이 멤버 기록이 아직 없음)` && nmb.line.mem_src === 'db' && noteOf(nmb) === back,
    `no_member: told in the chat ("${noteOf(nm1)}"), "돌아옴" on the way back (${nmb.line.mem_src})`);
}
resetDb((w) => db1(w, `DELETE FROM events WHERE event_id = ${evRow(1)}`));
ok((await decide()).line.mem_src === 'file:pre_b1', 'the first event not a session_start: file:pre_b1');

// ---- on + compare
resetDb();
compare = true;
const cp = await decide();
L = readLog().at(-1);
ok(cp.line.mem_src === 'db' && L.cmp && L.cmp.mismatch === 0, `on + compare: the database answers and is compared (mismatch ${L.cmp?.mismatch})`);
compare = false;

// ---- B10: a memsql notice in the world chat file is never heard (the file path leaves it out, as the database's will)
{
  const { FileStore } = await import('../memstore.mjs');
  const cf = path.join(root, world, 'chat.jsonl'), before = fs.readFileSync(cf, 'utf8');
  const heardNow = () => { const s = FileStore.open({ root, world, member: 'claude', game }); const h = s.heard(); return { ids: h.lines.map((l) => l.h.id), extra: h.extraCount }; };
  const h0 = heardNow();
  const note = (id, t, kind, text) => JSON.stringify({ v: 2, id, sess: 'c1', seq: 0, t, clock: '2026-11-01T10:00:00.000+09:00', play: 476, play_of: 'claude', plays: { claude: 476 }, world, from_id: 'claude', from: 'Claude', role: 'notice', in_talk: false, notice_kind: kind, source: 'AIPlanner.cs:1', to: [], to_names: [], to_all: false, text, tile: null });
  fs.appendFileSync(cf, `${note('c1.n9', 1795300476, 'memsql', '[기억] Claude: 기억 DB 읽기 돌아옴')}\n${note('c1.n10', 1795300477, 'status', '[Claude] 상태')}\n`);
  const h1 = heardNow();
  ok(!h1.ids.includes('c1.n9') && h1.ids.includes('c1.n10') && h1.extra === h0.extra, `B10: the memsql notice is neither a heard line nor a kept notice; a status notice after it still is (${h1.ids.join(',')})`);
  fs.writeFileSync(cf, before);
}

// ---- review 중요-1: the last join's session_end missing in the database, the join-end switch on (the bridge's default) —
// the last-join hint reads it: that decision (the next join's first) goes to the files; with the switch off it is excused
{
  const w2 = 'f'.repeat(32), d2 = path.join(root, w2, 'claude'), T0 = Math.floor(Date.now() / 1000) - 3600;   // an hour ago: decide() answers at Date.now() and the hint drops a join past maxGapHours (72 h) — a fixed T0 (1795400000) expired on 2026-11-26
  fs.mkdirSync(d2, { recursive: true });
  const ln = (o) => JSON.stringify({ world: w2, char: 'claude', src: 'game', run: null, ents: [], ...o });
  fs.writeFileSync(path.join(d2, 'events.jsonl'), [
    ln({ id: 1, sess: 'a1', t: T0, play: 0, kind: 'session_start', d: { goal_runs: 0, play: 0, repaired: '' } }),
    ln({ id: 2, sess: 'a1', t: T0 + 10, play: 10, kind: 'order', ents: ['player:Luminous'], d: { id: 4, text: '@모두 자율적으로 행동해', was: '', now: '따름', why: '', host: 'Luminous' } }),
    ln({ id: 3, sess: 'a1', t: T0 + 20, play: 20, kind: 'order', ents: ['player:Luminous'], d: { id: 4, text: '@모두 자율적으로 행동해', was: '따름', now: '접속끝', trigger: 'session_end', note: '', ago_s: 10 } }),
    ln({ id: 4, sess: 'a1', t: T0 + 21, play: 21, kind: 'session_end', d: { reason: 'leave', closed: 1, orders: [4], last_report: 1 } }),
    ln({ id: 5, sess: 'a2', t: T0 + 600, play: 21, kind: 'session_start', d: { goal_runs: 0, play: 21, repaired: '' } }),
  ].join('\n') + '\n');
  fs.writeFileSync(path.join(d2, 'exp_state.json'), JSON.stringify({ play: 21 }));
  const db2 = path.join(root, w2, 'memory.sqlite');
  ok(/REPLAY OK/.test(replayWorld(path.join(root, w2), db2)), 'review 중요-1 world replayed');
  { const w = new DatabaseSync(db2); w.exec("PRAGMA foreign_keys = OFF; DELETE FROM events WHERE member_id = 'claude' AND source_event_id = 4"); w.close(); }
  _dropCaches();
  const ljOn = mk(memRead, { on: () => true, maxGapHours: () => 72 }), ljOff = mk(memRead, { on: () => false, maxGapHours: () => 72 });
  const a = await decide(ljOn, { w: w2 }), la = readLog().at(-1);
  const b = await decide(ljOff, { w: w2 }), lb = readLog().at(-1);
  ok(a.line.mem_src === 'file:gap' && la.fallback === 'gap@4' && /자율적으로/.test(a.turn) && a.line.last_join?.given === true,
    `join-end on: the missing session_end is a hole (${a.line.mem_src}) — the files give the last-join hint (${JSON.stringify(a.line.last_join)})`);
  ok(b.line.mem_src === 'db' && lb.checks.holes.some((h) => h.a === 4 && h.excused === 'session_end'), `join-end off: the same hole excused, the database answers (${b.line.mem_src})`);
}

// ---- the time of a decision
const ms = readLog().filter((l) => l.src === 'db').map((l) => l.ms.db || 0).sort((a, b) => a - b);
console.log(`  (database read per decision on this world: median ${ms[ms.length >> 1]} ms, max ${ms.at(-1)} ms over ${ms.length})`);

// ---- the bridge itself (bridge.mjs memRead): the mark files, read on every call (port 0: no fixed port).
// memsql 기본 켬 (2026-11-25): on by default — config memSqlRead "off" (the off bytes pinned) and logs/memsql-read.off turn it off
{
  const { spawn } = await import('node:child_process');
  const http = await import('node:http');
  fs.writeFileSync(path.join(T, 'fake.mjs'), "export default async () => ({ ok: true, text: JSON.stringify({ decision: 'hold', why: 'w' }), ms: 5, detail: '' });");
  const body = { member: 'claude', world, report_id: 3, goal_rev: 1, report: { wake: { trigger: 'goal_done' }, state: { body: { me: { tile: '3,4' } } } } };
  // one bridge with this config (memSqlRead given or not) and logs folder; steps: [mark file to write before the post | null]
  const run = async (name, cfgExtra, steps) => {
    const BL = path.join(T, `bridge-logs-${name}`), cfg = path.join(T, `config-${name}.json`);
    fs.mkdirSync(BL, { recursive: true });
    fs.writeFileSync(cfg, JSON.stringify({ aiPlayers: root, promptSelect: false, nonSpeechObserve: { on: false }, ...cfgExtra }));
    const child = spawn(process.execPath, [path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'bridge.mjs')], {
      env: { ...process.env, AI_BRIDGE_HOME: T, AI_BRIDGE_PORT: '0', AI_BRIDGE_CONFIG: cfg, AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), MEM_FRONT: '0', AI_BRIDGE_MEMBERS: 'claude', AI_BRIDGE_LOGS: BL },
      stdio: ['ignore', 'pipe', 'pipe'] });
    let text = '';
    child.stdout.on('data', (d) => (text += d)); child.stderr.on('data', (d) => (text += d));
    const port = await new Promise((r) => { const t = setInterval(() => { const m = /listening on http:\/\/127\.0\.0\.1:(\d+)/.exec(text); if (m) { clearInterval(t); r(+m[1]); } }, 50); setTimeout(() => { clearInterval(t); r(0); }, 20000); });
    const post = (b) => new Promise((resolve) => { const req = http.request({ host: '127.0.0.1', port, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json' } }, (res) => { let t = ''; res.on('data', (d) => (t += d)); res.on('end', () => resolve(JSON.parse(t))); }); req.on('error', () => resolve(null)); req.end(JSON.stringify(b)); });
    resetDb();
    const rs = [];
    for (const mark of steps) { if (mark) fs.writeFileSync(path.join(BL, mark), ''); rs.push(await post(body)); }
    child.kill();
    const pl = port ? fs.readFileSync(path.join(BL, 'plan.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l)).filter((o) => o.member) : [];
    return { port, rs, pl, text };
  };
  const A = await run('off', { memSqlRead: 'off' }, [null, 'memsql-read.on', 'memsql-read.off']);
  { const { port, rs: [r0, r1, r2], pl, text } = A;
    ok(port > 0 && r0?.ok && r1?.ok && r2?.ok && pl.length === 3 && !('mem_src' in pl[0]) && pl[1].mem_src === 'db' && !('mem_src' in pl[2]) && /memory sqlite read on/.test(text) && !/memory sqlite read on[\s\S]*memory sqlite read on/.test(text),
      `bridge.mjs: config memSqlRead "off" — off; logs/memsql-read.on — the database (mem_src ${pl[1]?.mem_src}); memsql-read.off wins — off again; "memory sqlite read on" printed once`, text.slice(-600));
    ok(JSON.stringify(Object.keys(r0)) === JSON.stringify(Object.keys(r2)), 'bridge.mjs: the reply keys of off before and after the same'); }
  const B = await run('default', {}, [null, 'memsql-read.off']);
  { const { port, rs: [r0, r1], pl, text } = B;
    ok(port > 0 && r0?.ok && r1?.ok && pl.length === 2 && pl[0].mem_src === 'db' && !('mem_src' in pl[1]) && /memory sqlite read on/.test(text) && JSON.stringify(Object.keys(r1)) === JSON.stringify(Object.keys(A.rs[0])),
      `bridge.mjs: nothing set — on by default (mem_src ${pl[0]?.mem_src}, "memory sqlite read on"); logs/memsql-read.off — off, the reply keys of off`, text.slice(-600)); }
}

// B6: the recorder and its live DB feed write the same run together. Keep the writer's test world
// (not a plan request's 32 hex digits) and exercise the read switch directly, without replaying files.
{
  const dir = path.join(T, 'orders'), w = 'w-test-0001', member = 'claude';
  const players = path.join(dir, 'AIPlayers'), baseDir = path.join(players, w);
  fs.mkdirSync(dir);
  execFileSync('dotnet', [buildCoreTests(), '--memdb-e2e', dir, 'orders'], { encoding: 'utf8' });
  const lines = name => fs.readFileSync(path.join(baseDir, member, name + '.jsonl'), 'utf8').trim().split('\n').map(l => JSON.parse(l));
  const events = lines('events'), ends = lines('goals');
  const db = new DatabaseSync(path.join(baseDir, 'memory.sqlite'), { readOnly: true });
  try {
    const summaries = db.prepare('SELECT e.payload_json, g.summary_json FROM goal_runs g JOIN events e ON e.event_id = g.end_event WHERE g.member_id = ? ORDER BY g.start_sequence').all(member);
    ok(events.length === 18 && ends.length === 5 && equal(events.filter(e => e.kind === 'goal_end').map(e => e.d), ends)
      && equal(summaries.map(r => JSON.parse(r.payload_json)), ends) && equal(summaries.map(r => JSON.parse(r.summary_json)), ends),
      'B6 orders: all five goal_end bodies match goals.jsonl, events.payload_json and goal_runs.summary_json');
  } finally { db.close(); }

  const open = createMemoryOpener(undefined, undefined, memRead);
  const queries = [{ q: 'goal', key: 'g:farm' }, { q: 'about', target: 'p:Luminous' }, { q: 'follow', id: 'r:' + ends[0].run }];
  const places = '과거 성공 위치 12곳 (3구역, 재작업은 구역별로 farm 단계를 나눠 이 안의 가능한 칸만. 합치면 다른 칸 포함) where1: x=14 y=-5…-4 / where2: x=15 y=-7…-4 / where3: x=16…17 y=-6…-4';
  let baseline;
  for (const label of ['off', 'shadow', 'on', 'on+compare']) {
    compare = label === 'on+compare';
    mode = compare ? 'on' : label;
    const ctx = await open({ root: players, world: w, member, game, joinEnd: true, recvAt: Date.now(), reportId: ++rid });
    const store = ctx.store, check = mode === 'off' ? null : readLog().at(-1);
    const compared = mode === 'shadow' || compare;
    ok(store.rows().length === 18 && ctx.memSrc === ({ shadow: 'file', on: 'db' })[mode]
      && (mode === 'off' || (check?.world === w && check.report_id === rid && !check.fallback && check.n.files_ev === 18 && check.n.db_ev === 18
        && (compared ? check.cmp?.g1.common === 18 && check.cmp.mismatch === 0 : !check.cmp))),
      'B6 ' + label + ': expected source and 18 events, no fallback', JSON.stringify(check));
    const attempts = [...store.runs()];
    ok(equal(store.rows().filter(r => r.kind === 'order').map(r => [r.id, r.oid]), [[3, 7], [9, 7]])
      && equal(attempts.map(u => [u.ev, u.ordersSet, u.ordersEnd, u.resets]), [
        [6, [7], [7], 0], [10, [7], [7], 0], [13, [], [], 1], [15, undefined, undefined, 0], [17, undefined, undefined, 0]])
      && attempts.every((u, i) => u.run === ends[i].run && u.sess === ends[i].sess && u.start === ends[i].start && u.outcome === ends[i].outcome)
      && attempts[4].sess !== store.row(17).sess && equal(attempts[0].acts, [{ ...ends[0].acts[0], tilesMore: 0 }]),
      'B6 ' + label + ': order ids, carried/empty/unknown ids, reset, original session and harvested tiles');

    const answers = queries.map(q => [runQuery(ctx, q), runQuery(ctx, q, { wantTiles: true })]);
    if (mode === 'off') {
      baseline = answers;
      for (const [i, [plain, located]] of answers.entries()) {
        ok(!plain.err && !located.err && plain.hits > 0 && located.hits === plain.hits
          && [plain, located].every(a => a.text.includes('수확 목표 12/15칸, 목표 기준 3칸 남음') && a.text.includes('다른 목표로 바뀜'))
          && plain.text.includes('x=14') === (queries[i].q === 'follow') && located.text.includes(places), 'B6 ' + queries[i].q + ': progress, replacement and locations (an opened event says them unasked)', located.text);
      }
      ok(answers[1][0].text.includes('호스트가 취소'), 'B6 about: the store run was stopped by the host', answers[1][0].text);
    } else {
      // (what only the database keeps, the people near, is taken out: memdb-equal stripNew)
      const kept = (l) => l.map((pair) => pair.map((r) => [stripNew(r.text), r.err]));
      ok(equal(kept(answers), kept(baseline)), 'B6 ' + label + ': the same goal/about/follow answers, with and without locations');
    }
  }
}

// Reopen a damaged exp_state through ExpRecorder.Load. Null overflow is unknown, an absent field is zero.
{
  const dir = path.join(T, 'recovered-acts'), w = 'w-test-0001', member = 'claude';
  const players = path.join(dir, 'AIPlayers');
  fs.mkdirSync(dir);
  execFileSync('dotnet', [buildCoreTests(), '--memdb-e2e', dir, 'recovered-acts'], { encoding: 'utf8' });
  const ended = JSON.parse(fs.readFileSync(path.join(players, w, member, 'goals.jsonl'), 'utf8').trim());
  const [harvest, water, hoe] = ended.acts;
  ok(ended.outcome === 'unknown' && !('acts_fail_more' in ended) && harvest.ok === 1 && !('fail' in harvest)
    && harvest.tiles_more === null && equal(harvest.tiles, []) && water.fail === 2 && equal(water.tiles, [[16, -5]])
    && !('tiles_more' in water) && !('tiles_more' in hoe) && equal(hoe.tiles, [[17, -4]]),
    'C4 recovery: invalid overflow is null, explicit and omitted zero retain their tiles', JSON.stringify(ended));
  const events = fs.readFileSync(path.join(players, w, member, 'events.jsonl'), 'utf8').trim().split('\n').map(line => JSON.parse(line));
  const db = new DatabaseSync(path.join(players, w, 'memory.sqlite'), { readOnly: true });
  try {
    const rows = db.prepare('SELECT e.payload_json, g.summary_json FROM goal_runs g JOIN events e ON e.event_id = g.end_event WHERE g.member_id = ?').all(member);
    ok(equal(events.filter(e => e.kind === 'goal_end').map(e => e.d), [ended]) && rows.length === 1
      && equal(JSON.parse(rows[0].payload_json), ended) && equal(JSON.parse(rows[0].summary_json), ended),
      'C4 the recovered event and summary preserve null and omitted overflow identically in files and SQLite');
  } finally { db.close(); }
  const open = createMemoryOpener(undefined, undefined, { ...memRead, state: new Map() });
  compare = false;
  for (mode of ['off', 'on']) {
    const ctx = await open({ root: players, world: w, member, game, joinEnd: true, recvAt: Date.now(), reportId: ++rid });
    const run = ctx.store.run(ended.run);
    const answer = runQuery(ctx, { q: 'goal', key: 'g:farm' }, { wantTiles: true });
    ok(ctx.memSrc === (mode === 'on' ? 'db' : undefined) && !answer.err && answer.hits === 1
      && run?.acts[0].failUnknown && run.acts[0].ok === 1 && !run.actsFailMore && run.acts[1].fail === 2
      && equal(run.acts.map(a => [a.act, a.moreUnknown ? null : a.tilesMore]), [['farm.harvest', null], ['farm.water', 0], ['farm.hoe', 0]])
      && answer.text.match(/초과 수 미상/g)?.length === 1
      && answer.text.includes('위치 미확정') && answer.text.includes('수량 대조 불가') && !answer.text.includes('x=14')
      && answer.text.includes('x=16 y=-5') && answer.text.includes('x=17 y=-4') && answer.text.includes('실패 기록 2건')
      && !answer.text.includes('실패 기록 1건') && !answer.text.includes('별도 실패 기록 초과'),
      'C4 ' + mode + ': re-read the recovered event without inventing a failure count or a harvest location', answer.text);
  }
}
// ---- G2 5-part (seen/held/fought/patterns/variants) db_ahead vs mismatch checks
{
  const { g2 } = await import('../memsql-read.mjs');
  const mkStore = (known, ev0 = 100) => ({ known: () => known, index: { ev: [{ t: ev0 }] } });
  const baseK = {
    seen: new Map([[3005, 1000]]), held: new Map(), fought: new Map([[3005, 1010]]),
    patterns: new Map([['3005:mortar:9300', 1020]]), variants: new Map([['3004:1:0', 1030]]),
    input: { tiles: [], dropSrc: [], dropItem: [] },
  };
  const aheadDb = {
    seen: new Map([[3005, 1000]]), held: new Map(), fought: new Map([[3005, 1010], [3004, 1050]]),
    patterns: new Map([['3005:mortar:9300', 1020], ['3005:mortarFloor:9300', 1060]]),
    variants: new Map([['3004:1:0', 1030], ['3001:2:180', 1070]]),
    input: { tiles: [], dropSrc: [], dropItem: [] },
  };
  const rAhead = g2(mkStore(baseK), mkStore(aheadDb), { lastCommitUtc: 1080 });
  const staleDb = {
    ...baseK,
    patterns: new Map([['3005:mortar:9300', 1020], ['3005:enrage', 1015]]),
    variants: new Map(),
  };
  const rMis = g2(mkStore(baseK), mkStore(staleDb), { lastCommitUtc: 1080 });
  ok(rAhead.mismatch === 0 && rAhead.db_ahead === 3 && rMis.mismatch === 2 && rMis.db_ahead === 0,
    `G2 5-part experience check: db_ahead (${JSON.stringify(rAhead)}) vs mismatch (${JSON.stringify(rMis)})`);
}
fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `\n${fails} of ${checks} CHECKS FAILED` : `\nMEMSQL READ CHECKS OK (${checks})`);
process.exit(fails ? 1 : 0);
