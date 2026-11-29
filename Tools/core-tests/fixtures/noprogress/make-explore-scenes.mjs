// Makes the explore-judge fixture (core-tests EXJ) from a scene record of the game (scenes-*.jsonl.gz):
//   node make-explore-scenes.mjs <scenes.jsonl.gz> <out.tsv> [scene numbers… | all-explore]
// Per scene: where the character stood, its observed walk map at that decision (AITravel.State.Map from the memory
// journal), the 4x4 zones it had stood on (AIMemory.State._visited), and every choice that was sent (kind, key, text).
// Map rows, top row first: '?' never observed, '.' walkable, 'W' blocked with a wall layer (tile journal: a layer
// "35.<tileset>" = TileType.wall), 'R' blocked without a wall but with a big-root layer ("131.<tileset>" =
// TileType.bigRoot: the dig walk cuts it), 'o' blocked without either (water, pit, an object's cell) or with no tile record.
// The scenes of explore-scenes-0719.tsv are the twelve of the decision-model simulation (sim-1, 2026-11-11).
import fs from "node:fs"; import zlib from "node:zlib";
const [src, out, ...which] = process.argv.slice(2);
const SIM = [179, 181, 163, 197, 281, 307, 311, 315, 333, 317, 394, 404];
const L = zlib.gunzipSync(fs.readFileSync(src)).toString("utf8").split("\n").filter(Boolean).map(x => JSON.parse(x));
const dec = L.filter(o => o.legacy), mem = L.filter(o => o.j === "mem"), tile = L.filter(o => o.j === "tile");
const num = d => +d.id.split("-")[1];
const all = which[0] === "all-explore";
const want = all ? null : new Set((which.length ? which.map(Number) : SIM));
const map = new Map(), visited = new Set(), tiles = new Map(); let mi = 0, ti = 0;
const lines = ["# explore-judge fixture (make-explore-scenes.mjs): scene n t atX atY ox topY / choice kind key desc / visited zones / row… / end"];
let n = 0;
for (const d of dec) {
  for (; mi < mem.length && mem[mi].rev <= d.W.memRev; mi++) for (const [k, v] of mem[mi].ch) {
    if (k.startsWith("AITravel.State.Map|")) { const c = JSON.parse(k.slice(19)); const key = c.X + "," + c.Y; if (v === null || v === undefined) map.delete(key); else map.set(key, v === "true"); }
    else if (k.startsWith("AIMemory.State._visited|")) { const c = JSON.parse(k.slice(24)); if (v === null) visited.delete(c[0] + "," + c[1]); else visited.add(c[0] + "," + c[1]); }
  }
  for (; ti < tile.length && tile[ti].rev <= (d.W.tiles?.revEnd ?? -1); ti++) { if (tile[ti].reset) tiles.clear(); for (const [k, v] of tile[ti].ch) { if (v === null) tiles.delete(k); else tiles.set(k, v); } }
  const explore = /\n목표: 탐험/.test(d.legacy.input);
  if (all ? !explore : !want.has(num(d))) continue;
  const p = JSON.parse(d.W.obs["w.me.pos"]); const at = [Math.round(p[0]), Math.round(p[2])];
  let x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
  for (const k of map.keys()) { const [x, y] = k.split(",").map(Number); x0 = Math.min(x0, x); x1 = Math.max(x1, x); y0 = Math.min(y0, y); y1 = Math.max(y1, y); }
  lines.push(["scene", num(d), d.hdr.tObs.toFixed(1), at[0], at[1], x0, y1].join("\t"));
  d.C.sent.forEach((s, i) => lines.push(["choice", s.kind, s.key, d.legacy.choices[i].desc.replace(/[\t\n]/g, " ")].join("\t")));
  lines.push("visited\t" + [...visited].join(" "));
  for (let y = y1; y >= y0; y--) { let row = "";
    for (let x = x0; x <= x1; x++) { const k = x + "," + y, st = map.get(k);
      const layers = (tiles.get(k) || "").split(",");
      row += st === undefined ? "?" : st ? "." : layers.some(l => l.startsWith("35.")) ? "W" : layers.some(l => l.startsWith("131.")) ? "R" : "o"; }
    lines.push("row\t" + row); }
  lines.push("end"); n++;
}
fs.writeFileSync(out, lines.join("\n") + "\n");
console.log("scenes", n, "->", out, fs.statSync(out).size, "bytes");
