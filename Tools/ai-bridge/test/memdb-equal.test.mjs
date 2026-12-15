// memdb-equal.test.mjs — gates E1 / E2 of 기억 SQLite B (B7·B9, 2026-11-24; design work/2026-11/2026-11-16-기억조회이전/
// design-v3.md 5.1, design-v2.md 4.5-1·2·3, design.md 9.3): FileStore and DbStore answer the same (memdb-equal.mjs), LINKS off.
//   node test/memdb-equal.test.mjs                 E1: a made-up world (every case below), replayed and compared — no
//                                                  difference at all; one member without known.json differs in its view
//                                                  note only (C5, design v1 D6) and is checked apart
//   node test/memdb-equal.test.mjs --real <root>   E2: every world of a copy of AIPlayers — no defect; the known kinds
//                                                  counted [--queries <log> …]
//   node test/memdb-equal.test.mjs --e2            E2 on MEMDB_REAL (gates.sh memdb-real; MEMDB_REAL_QUERIES: ';'-separated
//                                                  front.jsonl / recall.jsonl copies for design v1 9.1 (h)); without it: SKIPPED
// The made-up world (design v2 4.5-1, v1 9.3 E1, v3 5.1): two sessions, the first in a rotated file; session_start,
// LoadClose (the unknown end before the next session_start), session_end and an order closed by the join's end (join-end
// switch off: kept aside); ids repeated (same session; and an id of the first session again in the second); a cut line;
// a line whose d is not JSON (NaN); ents without a prefix; about keys o: / n: / p: / area: (Korean, English, unknown);
// a down with the cause's tile and by; goal_end with an invalid c1 (c0's cell, d.tile) and a valid one; cell-only events;
// events with no place but a run (estimated); meals (new and old form); a host chat, an order, a plan result (plan steps),
// a problem; avoid_set / avoid_clear; base_set; area_enter; memory.json (stations, a pot that is a station, chests and
// contents, ores, water), the world's farm-plots.json, avoid-zones.json, known.json (seen, held, tiles, drops), chat.jsonl with a member away.
import fs from 'node:fs';
import path from 'node:path';
import { compareWorld, loggedQueries, makeWorld, replayWorld, summary, talkSnapshot, tmpDir } from './memdb-equal.mjs';
import { DatabaseSync } from 'node:sqlite';
import { findGame } from '../memory.mjs';
import { DbStore, foldExits, readDb } from '../memstore-db.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const arg = (k) => { const i = process.argv.indexOf(`--${k}`); return i > 0 ? process.argv[i + 1] : null; };
const args = (k) => process.argv.flatMap((a, i) => (a === `--${k}` ? [process.argv[i + 1]] : []));
const game = findGame().game;
if (!game) { console.log('memdb-equal: needs the game graph (KG_DATA)'); process.exit(2); }
if (process.env.AI_MEMGRAPH_LINKS) { console.log('memdb-equal: unset AI_MEMGRAPH_LINKS'); process.exit(2); }

let real = '';
const T = tmpDir('memdb-equal-');
const e2Root = arg('real') || (process.argv.includes('--e2') ? process.env.MEMDB_REAL || null : null);
if (process.argv.includes('--e2') && !e2Root) {
  console.log('MEMDB_REAL not set: E2 (memdb-real) SKIPPED');
} else if (e2Root) {
  // ---- E2 (B9): a copy of AIPlayers
  const root = e2Root, logged = loggedQueries([...args('queries'), ...String(process.env.MEMDB_REAL_QUERIES || '').split(';').filter(Boolean)]);
  console.log(`E2: every world of ${root}`);
  const tot = { total: 0, same: 0, different: 0, kinds: {}, relDiff: 0, worlds: 0, members: 0 }, defects = [];
  for (const world of fs.readdirSync(root).filter((w) => /^[0-9a-f]{32}$/.test(w)).sort()) {
    if (!fs.readdirSync(path.join(root, world)).some((m) => fs.existsSync(path.join(root, world, m, 'events.jsonl')))) continue;
    const db = path.join(T, `${world}.sqlite`), out = replayWorld(path.join(root, world), db);
    ok(/REPLAY OK/.test(out), `${world.slice(0, 8)}: replayed (${(out.match(/flushed=\w+ in \d+ ms/) || [''])[0]})`, out.split('\n').filter((l) => /DIFFERENT|REFUSED/.test(l)).join(' | '));
    const res = compareWorld({ root, world, dbFile: db, game, logged, log: console.log, links: true }), s = summary(res);
    for (const [k, v] of Object.entries(s.byPart || {})) (tot.byPart ??= {})[k] = ((tot.byPart ??= {})[k] || 0) + v;
    tot.worlds++; tot.members += res.members.length; tot.total += s.total; tot.same += s.same; tot.different += s.different; tot.relDiff += s.relDiff;
    for (const [k, v] of Object.entries(s.kinds)) tot.kinds[k] = (tot.kinds[k] || 0) + v;
    defects.push(...res.diffs.filter((d) => d.kind === 'defect'));
  }
  for (const d of defects.slice(0, 10)) console.log(`     ${d.tag.slice(0, 160)}\n       line ${d.line} file: ${d.file}\n               db:   ${d.db}`);
  ok(!defects.length && !tot.relDiff, `E2: ${tot.worlds} worlds, ${tot.members} members, ${tot.total} compared — same ${tot.same}, known kinds ${JSON.stringify(tot.kinds)}, relation rows ${tot.relDiff}`);
  real = `; E2 ${tot.worlds} worlds ${tot.members} members ${tot.total} compared (${JSON.stringify(tot.byPart)}), ${JSON.stringify(tot.kinds)}`;
} else {
  // ---- E1 (B7): the made-up world
  const root = path.join(T, 'AIPlayers'), world = 'e'.repeat(32);
  makeWorld(root, world, game);
  const where = 'pot:CookingPot@3,-7', key = 'cook:HeartBerry', run = 's2.2';
  const facility = [
    ['goal_start', run, { key, source: 'llm:claude#8' }],
    ['act', run, { v: 1, key, act: 'cook.put', res: 'fail', item: 'HeartBerry', step_item: 'HeartBerry', second: 'BombPepper',
      target: { type: 'pot', name: 'CookingPot', where }, tile: [3, -7], why_code: 'approach_no_path', why: '솥 접근', state: { way_id: 42, way_at: [3, -7] } }],
    ['goal_end', run, { key, run, outcome: 'blocked', kind: 'cook', item: 'HeartBerry', acts: [{ act: 'cook.put', where, item: 'HeartBerry', ok: 0, fail: 1 }] }],
    ['goal_start', 's2.3', { key: 'store', source: 'llm:claude#9' }],
    ['act', 's2.3', { v: 1, key: 'store', act: 'store', res: 'fail', item: '', step_item: '',
      target: { type: 'chest', name: 'chest', where: 'chest:42,10' }, tile: [42, 10], why_code: 'approach_no_path', why: '지목 상자 접근: 길 없음', state: { way_id: 51, way_at: [42, 10] } }],
    ['goal_end', 's2.3', { key: 'store', run: 's2.3', outcome: 'blocked', kind: 'store', item: '', acts: [{ act: 'store', where: 'chest:42,10', item: '', ok: 0, fail: 1 }] }],
    ['goal_start', 's2.4', { key: 'maintain', source: 'llm:claude#10' }],
    ['act', 's2.4', { v: 1, key: 'maintain', act: 'maintain.repair', res: 'fail', item: '', step_item: '',
      target: { type: 'station', name: 'SalvageAndRepairStation', where: 'station:SalvageAndRepairStation@-7,-3' }, tile: [-7, -3], why_code: 'approach_no_path', why: '정비 시설 접근: 길 없음', state: { way_id: 63, way_at: [-7, -3] } }],
    ['goal_end', 's2.4', { key: 'maintain', run: 's2.4', outcome: 'blocked', kind: 'maintain', item: '', acts: [{ act: 'maintain.repair', where: 'station:SalvageAndRepairStation@-7,-3', item: '', ok: 1, fail: 1, tiles: [[-7, -3]] }] }],
  ];
  fs.appendFileSync(path.join(root, world, 'claude', 'events.jsonl'), facility.map(([kind, r, d], i) =>
    JSON.stringify({ id: 33 + i, world, char: 'claude', t: 1795303300 + i, play: 621 + i, sess: 's2', kind, run: r, src: 'game', ents: [], d })).join('\n') + '\n');
  const db = path.join(T, 'memory.sqlite'), out = replayWorld(path.join(root, world), db);
  ok(/REPLAY OK/.test(out), 'the made-up world replayed into a new database (MemDbReplay: rotated file first, events in the file\'s order)', out.slice(0, 2000));
  const res = compareWorld({ root, world, dbFile: db, game, log: console.log, links: true });
  console.log(`  E1 compared by part ${JSON.stringify(res.byPart)}; E7 (links) differences by kind ${JSON.stringify(summary({ ...res, diffs: res.diffs.filter((d) => d.part === 'links') }).kinds)}`);
  const strict = res.diffs.filter((d) => !d.tag.includes('/grok ')), grok = res.diffs.filter((d) => d.tag.includes('/grok '));
  // review 중요-2 (HEAD): a kind held but never seen in known.json (AIKnowledge.Prefill: Wood, CopperBar, FoodRation here) stays
  // unseen in the database too — the known contract, the view and the fact lines of a host instruction naming it are the same
  const rq = res.members.find((x) => x.member === 'claude')?.retrieve || 0;
  ok(!res.diffs.some((d) => d.tag.includes('/claude ') && /known|retrieve/.test(d.tag)) && rq >= 8, `E1: held-only kinds stay unseen (the known contract and ${rq} instructions' fact lines the same)`);
  { const kinds = {}; for (const d of strict) { const k = `${d.kind} ${d.tag.replace(/^\S+ /, '').replace(/\{.*$/, '{…}').slice(0, 40)}`; kinds[k] = (kinds[k] || 0) + 1; } if (strict.length) console.log(JSON.stringify(kinds, null, 1)); }
  for (const d of strict.slice(0, 10)) console.log(`     ${d.tag.slice(0, 160)}\n       line ${d.line} file: ${d.file}\n               db:   ${d.db}`);
  ok(res.members.length === 3 && strict.length === 0 && res.relDiff === 0, `E1: claude, gpt — ${res.total - res.byPart.contract} query outputs and ${res.byPart.contract} contract parts byte for byte; the writer's relations = the JS reading on every row (${res.relDiff} differ)`, JSON.stringify(summary(res)));
  ok(grok.length > 0 && grok.every((d) => d.kind === 'C5 viewNote'), `E1: grok (no known.json) differs in the view note only (C5, v1 D6): ${grok.length} outputs`, JSON.stringify(grok.filter((d) => d.kind !== 'C5 viewNote').slice(0, 2)));
  const m = Object.fromEntries(res.members.map((x) => [x.member, x]));
  ok(m.claude && m.claude.rows === m.claude.dbRows && m.claude.rows >= 30 && m.claude.points === 9, `E1: claude rows ${m.claude?.rows} (rotated + main, repeats and cut lines out), points ${m.claude?.points} (the pot that is a station once)`);
  // the database's relations win where they differ from the JS reading of the same line, and are counted (relDiff)
  const db2 = path.join(T, 'tampered.sqlite');
  fs.copyFileSync(db, db2);
  { const w = new DatabaseSync(db2);
    w.exec(`UPDATE event_places SET x = 99, y = 99, cx = 6, cy = 6 WHERE event_id = (SELECT event_id FROM events WHERE member_id = 'claude' AND source = 'exp' AND source_event_id = 10)`);
    w.exec(`DELETE FROM event_entities WHERE role = 'about' AND event_id = (SELECT event_id FROM events WHERE member_id = 'claude' AND source = 'exp' AND source_event_id = 6)
      AND entity_id = (SELECT entity_id FROM entities WHERE kind = 'player_name' AND source_id = 'Gemini')`);
    w.close(); }
  const t2 = readDb({ file: db2, world, member: 'claude', game }), s2 = new DbStore(t2, { dir: path.join(root, world, 'claude') });
  const r10 = s2.row(10), r6 = s2.row(6);
  ok(t2.ok && t2.cache.index.relDiff === 2 && r10.tile.join(',') === '99,99' && r10.cell.join(',') === '6,6' && s2.place(r10).tile.join(',') === '99,99'
    && !r6.about.includes('p:Gemini') && !s2.byKey('p:Gemini').includes(r6) && s2.byKey(r6.about[0]).includes(r6),
    `E1: a place / about the database holds otherwise wins (row 10 tile ${r10?.tile}, row 6 about ${r6?.about}) and is counted (relDiff ${t2.cache?.index.relDiff})`, JSON.stringify(t2.cache?.index.relDiffs));
  // B11 review 중요-1 (HEAD 2026-11-24): the database took the world's talk late — only the last 2% of chat.jsonl went in by the
  // live path (W9); the file keeps all of it. Without the attach snapshot's talk part the LINKS comparison finds defects (the
  // heard lines before it: index, sections, near…); with it (each member's attach: the lines the database lacks, the audience by
  // the time line rule) no defect and no H6
  {
    const root2 = path.join(T, 'late', 'AIPlayers');
    makeWorld(root2, world, game);
    // review-2 사소-1: a clock set back — the file's last game notice (a live one) carries a time older than every line, and two
    // lines share one second: the order (n, the 2000 cap of the notices) must still be the file's
    const chatF = path.join(root2, world, 'chat.jsonl');
    { const L0 = fs.readFileSync(chatF, 'utf8').split('\n').filter((l) => l.trim()); const T0 = 1795300000;
      L0[L0.length - 1] = L0[L0.length - 1].replace(/"t":\d+/, `"t":${T0 + 1}`); L0[L0.length - 3] = L0[L0.length - 3].replace(/"t":\d+/, L0[L0.length - 2].match(/"t":\d+/)[0]);
      fs.writeFileSync(chatF, L0.join('\n') + '\n'); }
    const full = fs.readFileSync(chatF, 'utf8'), ls = full.split('\n').filter((l) => l.trim());
    fs.writeFileSync(chatF, ls.slice(Math.floor(ls.length * 0.98)).join('\n') + '\n');
    const dbL = path.join(T, 'late', 'memory.sqlite'), o1 = replayWorld(path.join(root2, world), dbL);
    fs.writeFileSync(chatF, full);
    const kindsOf = (res) => summary({ ...res, diffs: res.diffs.filter((d) => d.part === 'links' && !d.tag.includes('/grok ')) }).kinds;
    const before = kindsOf(compareWorld({ root: root2, world, dbFile: dbL, game, links: true }));
    const o2 = talkSnapshot(path.join(root2, world), dbL);
    const { _dropCaches } = await import('../memstore-db.mjs'); _dropCaches();
    const resL = compareWorld({ root: root2, world, dbFile: dbL, game, links: true }), after = kindsOf(resL);
    ok(/REPLAY OK/.test(o1) && /TALK OK/.test(o2) && (before.defect || 0) > 0 && !Object.keys(after).length,
      `E7: a late database (the last 2% of the talk live, a clock set back, a tie in one second, 2005 notices past the cap) — without the talk part ${JSON.stringify(before)}; after each member's talk part ${JSON.stringify(after)} (no defect, no H6)`, o2.split('\n').slice(0, 5).join(' | '));
    const o3 = talkSnapshot(path.join(root2, world), dbL);
    const u2 = new DatabaseSync(dbL, { readOnly: true }), nU = u2.prepare('SELECT COUNT(*) n FROM utterances').get().n, nA = u2.prepare('SELECT COUNT(*) n FROM utterance_audience').get().n, ids = new Set(ls.map((l) => JSON.parse(l).id)).size; u2.close();
    ok(/TALK OK/.test(o3) && nU === ids, `E7: the talk part again (a next attach): no line twice (${nU} utterances = ${ids} ids of the file; audience ${nA})`);
  }
  // B11 (HEAD: H2 / H3 / H4 removed): the exit records folded from takes and results by AITravel's own rules — the same scene
  // the result folder's C# replay (cap11: AITravel.NoteExitTaken / NoteExitResult cut from the source, MaxExitRecords 3) runs;
  // its state: g:1,2:E visits 2 steps 4 seq 5 · g:5,5:N 1 0 4 · g:20,0:S 1 0 6 (the placeholder), ExitSeq 9
  const P = '결과 확인 전에 기록이 끊김', ev = [];
  const tk = (k) => ev.push({ kind: 'exit_taken', payload: { key: k } }), rs = (k, o, s, a = false) => ev.push({ kind: 'exit_result', payload: { key: k, outcome: o, steps: s, aborted: a } });
  tk('g:1,2:E'); rs('g:1,2:E', '공간 3로 이어짐', 4); tk('g:5,5:N'); rs('g:5,5:N', '고른 출구가 사라짐', 0, true); tk('g:1,2:E'); rs('g:1,2:E', '고른 출구가 사라짐', 0, true); rs('g:9,9:W', 'x', 3);
  for (let i = 0; i < 4; i++) tk(`g:${20 + i},0:S`);
  const fx = foldExits(ev, 3).map((e) => `${e.key}:${e.visits}:${e.steps}:${e.seq}:${e.outcome}`).join('|');
  ok(fx === `g:1,2:E:2:4:5:공간 3로 이어짐|g:5,5:N:1:0:4:고른 출구가 사라짐|g:20,0:S:1:0:6:${P}`, `E1: the exit fold = AITravel's own rules (visits by takes, an aborted 0-step result only over the placeholder, trim) [${fx}]`);
  const fs2 = foldExits([{ kind: 'state_snapshot', payload: { part: 'travel', exits: [['g:1,2:E', 'a', 1, 2, 7], ['bad', 'b', 0, 1, 3]], exit_seq: 7 } }, ...ev.slice(0, 2)], 3).map((e) => `${e.key}:${e.visits}:${e.seq}:${e.outcome}`).join('|');
  ok(fs2 === 'g:1,2:E:3:9:공간 3로 이어짐', `E1: a travel snapshot sets the records and ExitSeq; the events after it go on from there [${fs2}]`);
  // ---- E6 (B11 design 2.4-2.6): 곁 · 이어짐 sections, B1_HEAD, the front's exemption, QUERY_HELP, lines (memTime only).
  // The replay writes no goal_runs (goals.jsonl is not replayed): a copy gets the two ended runs, one with its people near
  const db3 = path.join(T, 'nearby.sqlite');
  fs.copyFileSync(db, db3);
  { const w = new DatabaseSync(db3);
    const ev = (sid) => w.prepare(`SELECT event_id, committed_sequence FROM events WHERE member_id = 'claude' AND source = 'exp' AND source_event_id = ? AND kind = 'goal_end'`).get(sid);
    const e5 = ev(5), e29 = ev(29);
    w.prepare(`INSERT INTO goal_runs(member_id, run_id, outcome, end_event, end_sequence, nearby_known) VALUES('claude', 's1.1', 'done', ?, ?, 1), ('claude', 's2.1', 'failed', ?, ?, 0)`).run(e5.event_id, e5.committed_sequence, e29.event_id, e29.committed_sequence);
    const pn = (n) => { w.prepare(`INSERT OR IGNORE INTO entities(kind, scope, catalog_id, source_id, name, created_sequence) VALUES('player_name', 'world', '', ?, ?, 1)`).run(n, n); return w.prepare(`SELECT entity_id FROM entities WHERE kind = 'player_name' AND source_id = ?`).get(n).entity_id; };
    w.prepare(`INSERT INTO event_entities(event_id, ord, entity_id, role) VALUES(?, 90, ?, 'nearby_host'), (?, 91, ?, 'nearby')`).run(e5.event_id, pn('Luminous'), e5.event_id, pn('Gemini'));
    w.close(); }
  const { LINKS } = await import('../memderive.mjs');
  const { B1_HEAD, contextOf, createMemoryOpener } = await import('../memory.mjs');
  const { runQuery, QUERY_HELP } = await import('../memquery.mjs');
  const F = await import('../front.mjs');
  const saved = { ...LINKS }; LINKS.spatial = LINKS.text = LINKS.heard = true;
  try {
    const fc = createMemoryOpener(null)({ root, world, member: 'claude', game, tile: null, recvAt: 1 });
    const r3 = readDb({ file: db3, world, member: 'claude', game }), dc = contextOf(new DbStore(r3, fc.store.state), { world, member: 'claude', game, tile: null });
    const { failGroups } = await import('../fail-recheck.mjs');
    const groups = c => failGroups(c.store, [{ do: 'cook', item: 'HeartBerry', second: 'BombPepper', mode: 'put', where }], { noPathLive: new Set(['42,3,-7']) });
    ok(groups(fc).length === 1 && JSON.stringify(groups(fc)) === JSON.stringify(groups(dc)), 'file and SQLite agree on current NoPath and pot pair');
    const q = (c, x) => runQuery(c, x);
    const g1 = q(dc, { q: 'goal', key: 'g:gather:CopperOre' }), g2 = q(dc, { q: 'goal', key: 'g:gather:IronOre' }), f1 = q(dc, { q: 'follow', id: 'r:s1.1' }), e16 = q(dc, { q: 'follow', id: 'e:16' }), e3 = q(dc, { q: 'follow', id: 'e:3' });
    const NB = '[곁 · 보인 시도 1개의 끝날 때 곁(10타일 안, 그때 기준)]';
    ok(g1.text.endsWith(`${NB}\n- r:s1.1 끝날 때 곁: Luminous(호스트)·Gemini`) && g2.text.endsWith(`${NB}\n- r:s2.1 곁 기록 없음`) && f1.text.endsWith(`${NB}\n- r:s1.1 끝날 때 곁: Luminous(호스트)·Gemini`),
      'E6: 곁 — the people near at a shown attempt\'s end (the host marked), "곁 기록 없음" when not known; the last section of goal and follow r:', `${g1.text.slice(-200)}\n${g2.text.slice(-120)}`);
    ok(e16.text.endsWith('[이어짐 · 이 사건의 피할 곳·시도 끝 곁 1]\n- 피할 곳: tile:20,20') && e3.text.endsWith('[이어짐 · 이 사건의 피할 곳·시도 끝 곁 1]\n- r:s1.1 끝날 때 곁: Luminous(호스트)·Gemini'),
      'E6: 이어짐 — follow e: of an avoid_set gives its zone, of an event in an attempt the people near at its end', `${e16.text.slice(-120)}\n${e3.text.slice(-160)}`);
    const plain = (c) => [g1, g2, f1, e16, e3].map((x, i) => x.hits);
    const fq = [q(fc, { q: 'goal', key: 'g:gather:CopperOre' }), q(fc, { q: 'goal', key: 'g:gather:IronOre' }), q(fc, { q: 'follow', id: 'r:s1.1' }), q(fc, { q: 'follow', id: 'e:16' }), q(fc, { q: 'follow', id: 'e:3' })];
    const strip = (t) => t.split('\n').reduce((a, l) => { if (/^\[(곁|이어짐) · /.test(l)) a.cut = true; else if (!l.startsWith('- ')) a.cut = false; if (!a.cut) a.out.push(l); return a; }, { out: [], cut: false }).out.join('\n');
    ok(fq.every((x) => !/^\[(곁|이어짐) · /m.test(x.text)) && fq.every((x, i) => x.hits === plain()[i] && x.text === strip([g1, g2, f1, e16, e3][i].text)),
      'E6: the file path has no 곁 / 이어짐 section (FileStore: no nearby, no zoneOf); the database\'s result without them is the file\'s byte for byte, hits the same');
    ok(B1_HEAD.test(NB) && B1_HEAD.test('[이어짐 · 이 사건의 피할 곳·시도 끝 곁 1]') && !B1_HEAD.test('이어짐: o:1') && !B1_HEAD.test('[곁 없음]'), 'E6: B1_HEAD knows the families 곁 and 이어짐 (not the old "이어짐: <key>" line)');
    const part = `(1) {"q":"goal","key":"g:gather:CopperOre"}\n${g1.text}`, capped = F.capEntries(part, 'goal', 0).text;
    ok(capped.includes(NB) && capped.includes('- r:s1.1 끝날 때 곁: Luminous(호스트)·Gemini'), 'E6: the front\'s capEntries leaves the 곁 section whole (a B1 section)');
    ok(Object.keys(QUERY_HELP).join() === 'nearby,follow_links,t' && Object.values(QUERY_HELP).every((s) => s.length > 20 && Object.isFrozen(QUERY_HELP)), 'E6: QUERY_HELP holds the 곁 and 이어짐 sentences (frozen; put nowhere yet) and B12\'s t sentence');
    // lines (N2): only with memTime on; near's show filter comes with it (a line not drawn is not collected)
    const nl = q(dc, { q: 'goal', key: 'g:gather:CopperOre' });
    dc.memTime = true; const wl = q(dc, { q: 'goal', key: 'g:gather:CopperOre' }), wn = q(dc, { q: 'near', place: 'core', show: ['station'] }); dc.memTime = undefined;
    // (B12: with memTime on the text also carries the real times — taken out, it is the text without memTime; 기억고침묶음 1: one
    // time per line on the real clock in place of the play one — every time token normalised on both sides)
    const TT = (t) => t.replace(/(방금|\d+분 전|\d+(?:\.\d)?시간 전|어제 \d\d:\d\d|\d{1,2}\/\d{1,2} \d\d:\d\d)/g, 'T');
    const untime = (t) => TT(t.replace(/ · 끝 자리 tile:-?\d+,-?\d+(?:\(16칸 묶음 가운데\))?(?:\(장소 추정\))?/g, '')).replace(/, 끝 T/g, '');
    ok(!('lines' in nl) && Array.isArray(wl.lines) && wl.lines.length > 0 && wl.lines.every((l) => l.text && ['event', 'run', 'heard'].includes(l.kind) && 'play' in l && wl.text.includes(l.text)) && wl.text !== nl.text && untime(wl.text) === TT(nl.text) && Array.isArray(wn.lines) && !('_lines' in dc && dc._lines),
      `E6: lines only with memTime (${wl.lines?.length} lines: kind, id|run|h, t, play, each drawn in the text); without it no lines field; the text the same but B12's real times`);
    // E7 (design 4.1-4.3): the comparison sees what the database holds otherwise — a heard line one member's audience lacks is
    // counted as the heard boundary (H6: allowed live only, E1 / E2 expect 0 of it), a placed role lost is a defect
    const db4 = path.join(T, 'e7tamper.sqlite');
    fs.copyFileSync(db, db4);
    { const w = new DatabaseSync(db4);
      w.exec(`DELETE FROM utterance_audience WHERE member_id = 'claude' AND utterance_id = 'c2.n1'`);
      w.exec(`DELETE FROM event_entities WHERE role = 'placed'`);
      w.close(); }
    const { classifyLinks, stripNew } = await import('./memdb-equal.mjs');
    const r4 = readDb({ file: db4, world, member: 'claude', game }), d4 = contextOf(new DbStore(r4, fc.store.state), { world, member: 'claude', game, tile: null });
    const hq = { q: 'when', ago_min: [100000, 0], kind: 'heard' }, aq = { q: 'near', place: 'tile:3,4', radius: 8 };
    // review-2 중요-1: H6 only inside the member's hold / on / off windows (memderive heardNearHold, its command notices) —
    // claude has none in this world: c2.n1 (T0+3017) is a defect; with a hold notice just before it, H6
    const { heardNearHold } = await import('../memderive.mjs');
    const ft = q(fc, hq).text, dt = stripNew(q(d4, hq).text), T0 = 1795300000;
    const holdAt = [{ notice: true, noticeKind: 'command', fromId: 'claude', t: T0 + 3000, text: '[시험용] Claude 정지(hold) 켬: …' }, { notice: true, noticeKind: 'command', fromId: 'claude', t: T0 + 3100, text: '[시험용] Claude 정지(hold) 끔: …' }];
    const nots = fc.store.heard().notices();
    const kH = classifyLinks(ft, dt, (id) => id === 'c2.n1' && heardNearHold(nots, 'claude', T0 + 3017)), kH2 = classifyLinks(ft, dt, (id) => id === 'c2.n1' && heardNearHold(holdAt, 'claude', T0 + 3017)), kP = classifyLinks(q(fc, aq).text, stripNew(q(d4, aq).text));
    ok(kH === 'defect' && kH2 === 'H6 heard boundary' && kP === 'defect', `E7: a heard line the audience lacks with no hold / on / off of the member near it is a defect (${kH}); inside a hold window H6 (${kH2}); a lost "내가 놓음" is a defect (${kP})`);
    const kA = classifyLinks('x · 마지막으로 본 때 3분 전)', 'x · 마지막으로 본 때 방금)'), kW = classifyLinks('물가 tile:1,1 · 마지막으로 본 때 3분 전', '물가 tile:1,1 · 마지막으로 본 때 8분 전'), kC = classifyLinks('tile:1,2 상자', 'tile:1,2 상자 (같은 상자인지 미확인)');
    ok(kA === 'H7 last seen' && kW === 'H5 water seen' && kC === 'H1 chest unconfirmed' && classifyLinks('a 3번 감', 'a 2번 감') === 'defect', `E7: the classifier's kinds (H7 ${kA}, H5 ${kW}, H1 ${kC}; an exit visit count is a defect now: H2 removed)`);
  } finally { Object.assign(LINKS, saved); }
}
fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `\n${fails} of ${checks} CHECKS FAILED` : `\nMEMDB EQUAL CHECKS OK (${checks}${real})`);
process.exit(fails ? 1 : 0);
