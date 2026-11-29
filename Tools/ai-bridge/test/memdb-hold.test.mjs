// memdb-hold.test.mjs — B13 live fix, HEAD 2026-11-24 (work/2026-11/2026-11-24-B13-실기/fix-result.md 6): a member held by /ai hold
// for 6 min 30 s while another member talks, as in the B13 round 1 copy (claude held 16:13:24 ~ 16:20:02, 21 lines on the
// database side only). The database's audience comes by the live W9 path (core-tests --memdb-replay with MEMDB_REPLAY_LIVE:
// the game's state of each member per line -> AIChatReplay.ClockRuns, what AIExperience.ChatExtra gives the mod), the files'
// by the bridge's time line rule (heardRow). The file path: /ai hold stops the held member's play clock (AIBody.HeldTick skips
// the planner, so AIExperience.Tick does not run) — the chat lines keep its play stopped and the time line calls it away
// once the time held passes the slack. Expected: the heard lines the same in the middle of the hold, H6 only at its edges
// (memderive holdWindows), no mismatch. The old W9 (a held member counted as running) puts the hold's middle in the database
// only: a mismatch.
import fs from 'node:fs';
import path from 'node:path';
import { replayWorld, tmpDir } from './memdb-equal.mjs';
import { context, findGame } from '../memory.mjs';
import { readDb, DbStore, _dropCaches } from '../memstore-db.mjs';
import { g4 } from '../memsql-read.mjs';
import { LINKS } from '../memderive.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const game = findGame().game;
if (!game) { console.log('memdb-hold: needs the game graph (KG_DATA)'); process.exit(2); }

const T = tmpDir('memdb-hold-'), root = path.join(T, 'AIPlayers'), world = 'f'.repeat(32), W = path.join(root, world);
const T0 = 1795504000, ON = T0 + 200, OFF = ON + 390, END = T0 + 900;   // hold 6 min 30 s, as claude's in B13 round 1
for (const m of ['claude', 'gemini']) fs.mkdirSync(path.join(W, m), { recursive: true });
// claude: events every 20 s up to the hold, none while held (its brain and planner do not run), again 2 s after the release
const cPlay = (t) => (t <= ON ? t - T0 : t < OFF ? ON - T0 : ON - T0 + (t - OFF));   // its play clock stops while held
const ev = (m, id, t, play, kind) => JSON.stringify({ char: m, id, sess: `${m[0]}1`, t, play, kind, d: kind === 'session_start' ? { play } : {} });
const cl = [ev('claude', 1, T0, 0, 'session_start')];
const BASE = ON + 200;   // HEAD 2026-11-24: one host command's event inside the hold (base_set, written with the stopped play)
for (let t = T0 + 20, id = 2; t <= END; t += 20) { if (t > ON && t < OFF + 2) { if (t === BASE) cl.push(ev('claude', id++, t, cPlay(t), 'base_set')); continue; } cl.push(ev('claude', id++, t === OFF + 20 ? OFF + 2 : t, cPlay(t === OFF + 20 ? OFF + 2 : t), 'tick')); }
fs.writeFileSync(path.join(W, 'claude', 'events.jsonl'), cl.join('\n') + '\n');
const ge = [ev('gemini', 1, T0, 0, 'session_start')];
for (let t = T0 + 20, id = 2; t <= END; t += 20) ge.push(ev('gemini', id++, t, t - T0, 'tick'));
fs.writeFileSync(path.join(W, 'gemini', 'events.jsonl'), ge.join('\n') + '\n');
// the world talk: gemini says something every 30 s; claude's hold on / off notices (AITestControl.Hold's replies: a.Hold is
// set before the reply, so the hold-on notice is written held and the hold-off one not)
const line = (o) => JSON.stringify({ v: 2, world, clock: '', to: [], to_names: [], to_all: false, tile: null, in_talk: false, mention: false, sess: 'c1', seq: 0, play: -1, play_of: '', ...o });
const plays = (t) => ({ claude: +cPlay(t).toFixed(1), gemini: t - T0 });
const chat = [], live = {};
for (let t = T0 + 30, n = 1; t < END; t += 30, n++) {
  const id = `c1.g${n}`;
  chat.push({ t, s: line({ id, t, plays: plays(t), from_id: 'gemini', from: 'Gemini', role: 'member', text: `여기 구리 있음 ${n}` }) });
  if (t >= ON && t < OFF) live[id] = { claude: 'held' };
}
const notice = (id, t, text) => line({ id, t, plays: plays(t), from_id: 'claude', from: 'AI', role: 'notice', notice_kind: 'command', source: 'AITestControl.cs:1', text });
chat.push({ t: ON, s: notice('c1.n1', ON, '[시험용] Claude 정지(hold) 켬: 판단 모델·상위 계획 호출과 자동 행동을 멈춤. 풀기: /ai claude hold off') }); live['c1.n1'] = { claude: 'held' };
chat.push({ t: OFF, s: notice('c1.n2', OFF, '[시험용] Claude 정지(hold) 끔: 지금 상황에서 다시 판단') });
chat.sort((a, b) => a.t - b.t);
fs.writeFileSync(path.join(W, 'chat.jsonl'), chat.map((x) => x.s).join('\n') + '\n');
const liveFile = path.join(T, 'live.json');
fs.writeFileSync(liveFile, JSON.stringify({ lines: live }));

const saved = { ...LINKS };
LINKS.spatial = LINKS.text = LINKS.heard = true;
const compareHeld = (dbFile) => {
  _dropCaches();
  const fc = context({ root, world, member: 'claude', game, tile: null });
  const r = readDb({ file: dbFile, world, member: 'claude', game, joinEnd: true });
  const ds = new DbStore(r, fc.store.state);
  const ids = (h) => new Set((h?.lines || []).map((l) => l.h.id));
  const fi = ids(fc.store.heard()), di = ids(ds.heard());
  const fileOnly = [...fi].filter((x) => !di.has(x)), dbOnly = [...di].filter((x) => !fi.has(x));
  const tOf = new Map(chat.map((x) => [JSON.parse(x.s).id, x.t]));
  return { r, fi, di, fileOnly, dbOnly, tOf, G: g4(fc.store, ds, END + 10) };
};
try {
  process.env.MEMDB_REPLAY_LIVE = liveFile;
  const db = path.join(T, 'live.sqlite'), out = replayWorld(W, db);
  ok(/REPLAY OK/.test(out) && /by the live path/.test(out), 'the scene replayed, the talk by the live W9 path (MEMDB_REPLAY_LIVE)', out.split('\n').filter((l) => /chat|REPLAY/.test(l)).join(' | '));
  const c = compareHeld(db);
  const inBase = (t) => t >= BASE - 5 && t <= BASE + 65;
  const mid = [...c.tOf].filter(([id, t]) => /\.g/.test(id) && t > ON + 70 && t < OFF - 5 && !inBase(t)).map(([id]) => id);
  const edge = (id) => { const t = c.tOf.get(id); return (t >= ON - 5 && t <= ON + 65) || (t >= OFF - 5 && t <= OFF + 65) || inBase(t); };
  const baseLines = [...c.tOf].filter(([id, t]) => /\.g/.test(id) && t > BASE && t <= BASE + 60).map(([id]) => id);
  ok(baseLines.length === 2 && baseLines.every((id) => c.fileOnly.includes(id)),
    `the base_set inside the hold: the file's time line calls claude there again for about 60 s (${baseLines.join(',')} in the files only, H6), the database leaves it out`);
  const oneSide = [...c.fileOnly, ...c.dbOnly];
  ok(c.r.ok && mid.length >= 8 && mid.every((id) => !c.fi.has(id) && !c.di.has(id)),
    `the hold's middle (${mid.length} lines of gemini's): heard on neither side — the file's time line calls the held member away, the database leaves it out (ClockRuns)`);
  ok(oneSide.every(edge) && !c.G.mismatch && (c.G.kinds.H6 || 0) === oneSide.length && (c.G.kinds.H6 || 0) <= 6,
    `one-side heard lines only at the hold's edges, all H6, no mismatch (files only ${c.fileOnly.join(',') || '-'}; database only ${c.dbOnly.join(',') || '-'}; G4 ${JSON.stringify(c.G)})`);
  ok([...c.fi].filter((id) => !oneSide.includes(id)).length > 10 && [...c.fi].filter((id) => c.di.has(id)).length === [...c.fi].length - c.fileOnly.length,
    `outside the edges the heard lists are the same (${[...c.fi].length} file / ${[...c.di].length} database)`);
  // the old W9 (the held member counted as running): the hold's middle in the database only — a mismatch (the live B13 shape)
  const oldLive = path.join(T, 'live-old.json');
  fs.writeFileSync(oldLive, JSON.stringify({ lines: {} }));
  process.env.MEMDB_REPLAY_LIVE = oldLive;
  const dbOld = path.join(T, 'old.sqlite'); replayWorld(W, dbOld);
  const o = compareHeld(dbOld);
  ok(o.dbOnly.length >= 8 && o.G.mismatch >= 8 && o.dbOnly.every((id) => c.tOf.get(id) >= ON && c.tOf.get(id) < OFF + 1),
    `(the old audience) a held member kept running: ${o.dbOnly.length} lines of the hold on the database side only, G4 mismatch ${o.G.mismatch} — what this fix removes`);
} finally {
  delete process.env.MEMDB_REPLAY_LIVE;
  Object.assign(LINKS, saved);
}
fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `MEMDB HOLD CHECKS OK (${checks})`);
process.exit(fails ? 1 : 0);
