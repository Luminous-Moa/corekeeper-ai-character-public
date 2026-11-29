// room-windows.mjs — 이동탐험 커밋 3 (설계 1-4 시험 10, 7장 커밋 3): the windows the room model was measured on, written out for
// the C# analysis, with what the JS port of the analysis (room-measure/lib.js, read only) says of each.
//   node Tools/core-tests/room-windows.mjs <room-measure dir> <evidence root (work/2026-11)> <out dir>
//   dotnet run -c Release --project Tools/core-tests -- --room-check <out dir>      (prints the C# / JS table, and the times)
// Nothing of the maps is kept in the repository: the out dir is outside it. Windows: the 07:19 base at three times (the
// scene file's map journal replayed), the temple of the b39 map, the grid windows of the five saved maps (as run2.js: every
// 30 cells, 300 walkable cells or more), and the surroundings of (0,0) in those five.
// <name>.win: line 1 "cx cy", then 97 rows of 97 characters ('.' walkable, '#' blocked, '?' not seen), row 0 = the lowest y.
// js.tsv: name, candidate, rooms, junction rooms, connectors, the room sizes (largest first), cells of the largest room or
// junction, walkable cells. Candidates: A (the analysis as it was), B9 (islands), B9+F150n / B9+F300n (joined, junctions
// left out: what the C# analysis does), B9+F150 / B9+F300 (junctions joined too: what the design's table measured).
import fs from 'fs';
import path from 'path';
import { createRequire } from 'module';
const [dir, root, out] = process.argv.slice(2);
if (!dir || !root || !out) { console.error('usage: node room-windows.mjs <room-measure dir> <evidence root> <out dir>'); process.exit(2); }
const require = createRequire(import.meta.url);
const L = require(path.resolve(dir, 'lib.js')), M = require(path.resolve(dir, 'maps.js'));
const SC0719 = path.join(root, '2026-11-11-가방상자-실기4-수정본/evidence-live5/scenes/427baee01a4e0331/scenes-20261111-071936-05b38ff8c890.jsonl.gz');
const TM = {
  b39: '2026-11-13-채집후속/evidence-live11/ai-records/b39072f4c49d28bf6ab43b7b6a702d7f/gemini/travel-memory.json',
  w5009: '2026-11-11-채집스크립트/evidence-live10/ai-records/5009dffea461036e12d9fca925489626/gpt/travel-memory.json',
  ece0: '2026-11-11-채집스크립트/evidence-live10/ai-records/ece09945840f006888922e3bd7673f31/gemini/travel-memory.json',
  a665: '2026-11-11-채집스크립트/evidence-live10/ai-records/a66565fae4bf489b0ec9c119ec31add3/gemini/travel-memory.json',
  w72d5: '2026-11-11-채집스크립트/evidence-live10/ai-records/72d58151f403091c26e5d9ab4a4e459c/gemini/travel-memory.json',
};
const CANDS = { A: {}, B9: { islandMax: 9 }, 'B9+F150n': { islandMax: 9, groupCap: 150, capNoJunction: true }, 'B9+F300n': { islandMax: 9, groupCap: 300, capNoJunction: true },
  'B9+F150': { islandMax: 9, groupCap: 150 }, 'B9+F300': { islandMax: 9, groupCap: 300 } };
fs.mkdirSync(out, { recursive: true });
const rows = []; let n = 0;
function window(name, map, at) {
  const st = L.windowOf(M.getter(map), at[0], at[1]);
  let txt = at[0] + ' ' + at[1] + '\n';
  for (let y = 0; y < L.W; y++) { let line = ''; for (let x = 0; x < L.W; x++) { const v = st[y * L.W + x]; line += v === 1 ? '.' : v === 0 ? '#' : '?'; } txt += line + '\n'; }
  fs.writeFileSync(path.join(out, name + '.win'), txt); n++;
  for (const [c, opts] of Object.entries(CANDS)) { const m = L.summary(L.analyze(st, at[0], at[1], opts)); rows.push([name, c, m.rooms, m.junctions, m.connectors, m.sizes.join('.') || '-', m.biggest, m.walk].join('\t')); }
}
const nearestWalk = (map, [x, y]) => { for (let r = 0; r < 30; r++) for (let dx = -r; dx <= r; dx++) for (const dy of [-(r - Math.abs(dx)), r - Math.abs(dx)]) if (map.get((x + dx) + ',' + (y + dy)) === true) return [x + dx, y + dy]; return null; };
for (const t of [215, 400, 565]) window('base0719-t' + t, M.replayScene(SC0719, 'gemini', null, t).map, [5, 2]);
const maps = {}; for (const k of Object.keys(TM)) maps[k] = M.fromTravelMemory(path.join(root, TM[k])).map;
window('temple-b39', maps.b39, nearestWalk(maps.b39, [-85, 20]));
for (const key of Object.keys(TM)) {
  const map = maps[key]; let x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
  for (const k of map.keys()) { const [x, y] = k.split(',').map(Number); x0 = Math.min(x0, x); x1 = Math.max(x1, x); y0 = Math.min(y0, y); y1 = Math.max(y1, y); }
  for (let gx = x0 + 15; gx <= x1; gx += 30) for (let gy = y0 + 15; gy <= y1; gy += 30) {
    if (map.get(gx + ',' + gy) !== true) continue;
    if (L.analyze(L.windowOf(M.getter(map), gx, gy), gx, gy, {}).cells < 300) continue;
    window(`grid-${key}-${gx}_${gy}`, map, [gx, gy]);
  }
}
for (const key of Object.keys(TM)) window('home-' + key, maps[key], nearestWalk(maps[key], [0, 0]));
fs.writeFileSync(path.join(out, 'js.tsv'), rows.join('\n') + '\n');
console.log(`ROOM-WINDOWS wrote ${n} windows and js.tsv (${rows.length} rows) to ${out}`);
