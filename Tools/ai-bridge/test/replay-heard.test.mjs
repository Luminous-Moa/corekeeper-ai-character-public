// replay-heard.test.mjs — 기억 SQLite 묶음④ 검수 중요-1 (2026-11-23; design work/2026-11/2026-11-16-기억조회이전/design-v3.md
// 2.1 W9, D2, N1): the C# replay (Tools/core-tests/MemDbReplay.cs) writes a chat line's audience for a member only when the
// bridge's file path shows that line to it (memderive.mjs heardRow: its play in the line agrees with its own time line; a
// member turned off by /ai off keeps a stopped play and is away).
//   1. the shared table Tools/core-tests/fixtures/heard-present-table.json: heardRow's answer for every case (core-tests
//      MDB-SN7 holds MemDbReplay.HeardPresent to the same table)
//   2. a world replayed into a new database (dotnet CoreTests.dll --memdb-replay) and its utterance_audience (line, member)
//      pairs compared, as a set, with the pairs heardRow shows over the same folder (FileStore's time line of each member):
//      a made-up world with a member turned off in the middle (always), or a real copy: --root <AIPlayers copy> --world <id>
//   node Tools/ai-bridge/test/replay-heard.test.mjs [--root <dir> --world <id> [--graph <graph.json>]]
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { heardRow } from '../memderive.mjs';
import { FileStore } from '../memstore.mjs';
import { buildCoreTests } from './core-build.mjs';

const arg = (k) => { const i = process.argv.indexOf(k); return i > 0 ? process.argv[i + 1] : null; };

// 1. the table
const table = JSON.parse(fs.readFileSync(new URL('../../core-tests/fixtures/heard-present-table.json', import.meta.url), 'utf8'));
let cases = 0;
for (const c of table.cases) {
  const rows = table.timelines[c.tl].map(([t, play]) => ({ t, play }));
  const x = heardRow({ member: 'm', store: { rows: () => rows } }, { t: c.t, plays: c.pm == null ? {} : { m: c.pm }, playOf: '', play: -1 }, false, 0);
  assert.equal(!x.away, c.present, `${c.tl} t ${c.t} pm ${c.pm}: heardRow says ${x.away ? 'away' : 'present'}, the table ${c.present} (${c.why})`);
  cases++;
}
assert.ok(cases >= 13);

// 2. a world replayed and compared
const dll = buildCoreTests();
function compare(root, world, graph) {
  const dir = path.join(root, world), db = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'replay-heard-')), 'memory.sqlite');
  const out = execFileSync('dotnet', [dll, '--memdb-replay', dir, db, ...(graph ? [graph] : [])], { encoding: 'utf8' });
  const members = fs.readdirSync(dir).filter((m) => fs.existsSync(path.join(dir, m, 'events.jsonl')) || fs.existsSync(path.join(dir, m, 'memory.json')));
  const want = new Set();
  const ids = new Set();
  const lines = [];
  for (const l of fs.readFileSync(path.join(dir, 'chat.jsonl'), 'utf8').split('\n')) {
    let o; try { o = JSON.parse(l); } catch { continue; }
    if (!o || typeof o.id !== 'string' || ids.has(o.id)) continue;
    ids.add(o.id);
    lines.push({ id: o.id, t: +o.t || 0, play: Number.isFinite(+o.play) ? +o.play : -1, playOf: String(o.play_of || ''), plays: o.plays && typeof o.plays === 'object' ? o.plays : {} });
  }
  for (const m of members) {
    const store = FileStore.open({ root, world, member: m });
    for (const h of lines) if (m in h.plays && !heardRow({ member: m, store }, h, false, 0).away) want.add(`${h.id} ${m}`);
  }
  const conn = new DatabaseSync(db, { readOnly: true });
  const got = new Set(conn.prepare('SELECT utterance_id, member_id FROM utterance_audience').all().map((r) => `${r.utterance_id} ${r.member_id}`));
  const plays = lines.reduce((n, h) => n + members.filter((m) => m in h.plays).length, 0);
  conn.close();
  const extra = [...got].filter((x) => !want.has(x)), missing = [...want].filter((x) => !got.has(x));
  assert.ok(/REPLAY OK/.test(out), `the replay itself: ${out}`);
  assert.deepEqual({ extra: extra.slice(0, 10), missing: missing.slice(0, 10) }, { extra: [], missing: [] }, `${world}: the replay's audience = the pairs the file path shows (${got.size} rows, ${want.size} shown)`);
  return { rows: got.size, shown: want.size, plays, hidden: plays - want.size };
}

const made = () => {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'replay-heard-world-')), w = 'w-heard';
  const ev = (m, list) => { fs.mkdirSync(path.join(root, w, m), { recursive: true }); fs.writeFileSync(path.join(root, w, m, 'events.jsonl'), list.map(([id, t, play, kind, d]) => JSON.stringify({ id, sess: 's', t, play, kind, run: null, ents: [], src: 'game', d: d || {} })).join('\n') + '\n'); };
  // claude plays through; gpt is turned off at 1100 (its session_end, left out of the time line as FileStore does) and on again at 1800
  ev('claude', [[1, 1000, 0, 'session_start'], [2, 1500, 500, 'tick'], [3, 2100, 1100, 'tick']]);
  ev('gpt', [[1, 1000, 0, 'session_start'], [2, 1100, 100, 'tick'], [3, 1101, 100, 'session_end'], [4, 1800, 100, 'session_start'], [5, 2100, 400, 'tick'],
    [6, 2150, 450, 'eat', { play0: 300 }]]);
  const line = (id, t, plays, role = 'host') => JSON.stringify({ v: 2, id, sess: 'ab', seq: 0, t, play: -1, play_of: '', plays, from_id: 'host', from: 'L', role, in_talk: false, mention: false, to: [], to_names: [], to_all: false, text: id, tile: null });
  fs.writeFileSync(path.join(root, w, 'chat.jsonl'), [
    line('ab.n1', 1050, { claude: 50, gpt: 50 }),        // both in
    line('ab.n2', 1300, { claude: 300, gpt: 100 }),      // gpt off: its play stopped at 100
    line('ab.n3', 1700, { claude: 700, gpt: 100 }),      // still off
    line('ab.n4', 1900, { claude: 900, gpt: 200 }),      // on again
    line('ab.n5', 2000, { claude: 1000, gpt: 300, grok: 5 }),   // grok: no folder (not replayed)
  ].join('\n') + '\n');
  return { root, w };
};

const m = made();
const r1 = compare(m.root, m.w, null);
assert.deepEqual(r1, { rows: 8, shown: 8, plays: 10, hidden: 2 }, `the made-up world: ${JSON.stringify(r1)}`);
let real = '';
if (arg('--root') && arg('--world')) { const r = compare(arg('--root'), arg('--world'), arg('--graph')); real = `; ${arg('--world')}: audience rows ${r.rows} = shown ${r.shown} (plays of replayed members ${r.plays}, hidden as away ${r.hidden})`; }
console.log(`REPLAY HEARD CHECKS OK (${cases} table cases = heardRow; the made-up world: audience rows ${r1.rows} = shown ${r1.shown}, away ${r1.hidden} of ${r1.plays}${real})`);
