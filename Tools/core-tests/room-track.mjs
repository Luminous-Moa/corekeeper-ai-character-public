// room-track.mjs — 이동탐험 커밋 3 검수 3 반영: the recorded walks the room model was measured on (room-measure/track.js),
// written out for the C# analysis. Reads scene files (the map journal AITravel.State.Map and the body's cell at every
// request); nothing of them is kept in the repository — the out dir is outside it.
//   node Tools/core-tests/room-track.mjs <evidence root (work/2026-11)> <out dir>
//   dotnet run -c Release --project Tools/core-tests -- --room-track <out dir>
// <name>.trk: line 1 the label, then in file order "m x y v" (a map cell: 1 walkable, 0 blocked, - forgotten; from the
// start of the scene file, so the map at t0 is whole) and "p t x y" (the body's cell at a request between t0 and t1).
import fs from 'fs';
import path from 'path';
import zlib from 'zlib';
const [root, out] = process.argv.slice(2);
if (!root || !out) { console.error('usage: node room-track.mjs <evidence root> <out dir>'); process.exit(2); }
const SC0719 = '2026-11-11-가방상자-실기4-수정본/evidence-live5/scenes/427baee01a4e0331/scenes-20261111-071936-05b38ff8c890.jsonl.gz';
const SC11 = '2026-11-13-채집후속/evidence-live11/ai-records/scenes/f7a995a8b308f9f7/scenes-20261113-091145-d8a56bf212e5.jsonl.gz';
const WALKS = [
  ['1-base0719-205-570', SC0719, 'gemini', 205, 570, '07:19 base, the six minutes inside it (205~570 s)'],
  ['2-0719-570-2400', SC0719, 'gemini', 570, 2400, '07:19 after that, exploring outside the base (570~2400 s)'],
  ['3-live11-0-1600', SC11, 'gemini', 0, 1600, 'gather live 11, the exploring stretch (0~1600 s)'],
];
fs.mkdirSync(out, { recursive: true });
for (const [name, file, agent, t0, t1, label] of WALKS) {
  const lines = zlib.gunzipSync(fs.readFileSync(path.join(root, file))).toString('utf8').split('\n');
  const o = [label]; let pos = null, np = 0, nm = 0;
  for (const l of lines) {
    if (!l) continue; let d; try { d = JSON.parse(l); } catch { continue; }
    const who = d.a || (d.hdr && d.hdr.agent); if (agent && who && who !== agent) continue;
    if (d.j === 'mem' && d.ch) for (const [k, v] of d.ch) { if (!k.startsWith('AITravel.State.Map|')) continue; const c = JSON.parse(k.slice(19)); o.push(`m ${c.X} ${c.Y} ${v === null || v === undefined ? '-' : v === 'true' || v === true ? 1 : 0}`); nm++; }
    if ((d.j === 'state' || d.j === 'sdef') && d.ch) for (const [k, v] of d.ch) if (k === 's:AIMotion.State.lastTile') { try { pos = JSON.parse(v); } catch { } }
    if (d.hdr && d.hdr.tObs != null) { const t = d.hdr.tObs; if (t >= t1) break; if (t >= t0 && pos) { o.push(`p ${t} ${pos[0]} ${pos[1]}`); np++; } }
  }
  fs.writeFileSync(path.join(out, name + '.trk'), o.join('\n') + '\n');
  console.log(`ROOM-TRACK ${name}: ${nm} map lines, ${np} requests`);
}
