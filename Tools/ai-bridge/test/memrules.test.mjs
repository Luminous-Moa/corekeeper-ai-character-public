// memrules.test.mjs — 기억 SQLite B2 (2026-11-23; design work/2026-11/2026-11-16-기억조회이전/design-v2.md 3.2 W1, 10-1;
// design-v3.md 2.1 W1): the rule table Tools/core-tests/fixtures/memrules-table.json. Each case is one event line (kind,
// ents, d) and the knowledge graph's ObjectID names it is read with; "js" is what the bridge's MemIndex.add makes of it
// (r.keys, r.about, r.tile, r.cell, r.planKeys, r.at). This test holds "js" to the JS of now; core-tests MDB-B2 holds the
// mod's writer rules (Core/AIMemRules.cs) to the same "js" — so the two sides answer one table.
//   node Tools/ai-bridge/test/memrules.test.mjs          check
//   node Tools/ai-bridge/test/memrules.test.mjs --write  (re)write the "js" answers of the cases (review the diff)
// Also: biome-ko.json is what memderive.mjs exports as BIOME_KO (the same object, key order included).
import assert from 'node:assert/strict';
import fs from 'node:fs';
import { fileURLToPath } from 'node:url';
import { MemIndex } from '../memstore.mjs';
import { BIOME_KO } from '../memderive.mjs';

const TABLE = fileURLToPath(new URL('../../core-tests/fixtures/memrules-table.json', import.meta.url));
const FILE_BIOME = JSON.parse(fs.readFileSync(new URL('../biome-ko.json', import.meta.url), 'utf8'));

// a JS value as the table keeps it: a number that is not finite (NaN) and undefined become null; a tile / cell part read
// as a number (a string "32" in d.tile stays "32" in r.tile — the C# side stores the number)
const num = (v) => { if (v === undefined || v === null) return null; const n = Number(v); return Number.isFinite(n) ? n : null; };
const pair = (p) => (p ? [num(p[0]), num(p[1])] : null);

function jsOf(c, games) {
  const names = games[c.game || 'kg'] || {};
  const game = { byName: new Map(Object.entries(names).map(([n, id]) => [n, `o:${id}`])), nodes: {} };
  const idx = new MemIndex('.', game);
  idx.add({ id: 1, kind: c.kind, t: 1000, play: 10, sess: 's', ents: c.ents, d: c.d });
  const r = idx.ev[0];
  if (!r) return null;
  return { keys: r.keys, about: r.about, tile: pair(r.tile), cell: pair(r.cell), planKeys: r.planKeys || [], at: r.kind === 'avoid_set' || r.kind === 'avoid_clear' ? r.at : null };
}

const table = JSON.parse(fs.readFileSync(TABLE, 'utf8'));
if (process.argv.includes('--write')) {
  for (const c of table.cases) c.js = jsOf(c, table.games);
  fs.writeFileSync(TABLE, JSON.stringify(table, null, 2) + '\n');
  console.log(`wrote ${table.cases.length} cases`);
}
let n = 0;
for (const c of table.cases) {
  assert.deepEqual(jsOf(c, table.games), c.js, `case ${c.name}: the table's js is not what MemIndex.add makes now`);
  n++;
}
assert.deepEqual(Object.entries(FILE_BIOME), Object.entries(BIOME_KO), 'memderive BIOME_KO is biome-ko.json (keys, names, order)');
assert(table.cases.length >= 20, 'the table has its cases');
console.log(`MEMRULES CHECKS OK (${n} cases; BIOME_KO = biome-ko.json, ${Object.keys(BIOME_KO).length} biomes)`);
