// craftask-fixture.mjs — makes Tools/core-tests/fixtures/craftask/k1-p7b.json: K1 scenes of the craft simulation (k1/scenes.json)
// with the request bodies its own code makes for the P7b wording (k1/yn-harness.mjs buildBody + VARIANTS.P7b), both orders.
// core-tests K1A reads each scene into Core/AICraftAsk.cs K1Facts, makes the words with K1Text and the body with AIYesNoBody.Build,
// and compares byte for byte: the game asks Celeris exactly what the simulation measured (제작 Celeris 설계 2-5).
//
//   node Tools/core-tests/craftask-fixture.mjs <…/work/2026-11/2026-11-13-제작-celeris-시뮬/k1>
//   node Tools/core-tests/craftask-fixture.mjs --check <k1 folder>    ("FIXTURE CHECK OK" when the simulation still makes the file)
// No call is made to the model and the API key is not read.
import fs from "node:fs"; import path from "node:path"; import crypto from "node:crypto"; import { fileURLToPath, pathToFileURL } from "node:url";
const check = process.argv[2] === "--check"; if (check) process.argv.splice(2, 1);
const k1 = process.argv[2];
if (!k1) { console.error("usage: node craftask-fixture.mjs [--check] <k1 folder of the craft simulation>"); process.exit(2); }
const H = await import(pathToFileURL(path.join(k1, "yn-harness.mjs")).href);
const sha = b => crypto.createHash("sha256").update(b).digest("hex");
const sources = {};
for (const f of ["yn-harness.mjs", "scenes.json", "questions.json"]) sources[f] = sha(fs.readFileSync(path.join(k1, f)));
// the scenes: two of each kind of target (craft with a round trip, place, farm, gather, explore, store, none with later steps, no later
// steps, later steps not known) plus the two the design names (K1-063 craft beside a furnace, K1-103 only a stored result later)
const kindOf = s => { const pl = s.상황.계획, r = (pl.뒤단계 || []).find(r => r.단계 === s.대상.단계); return (r ? r.종류 : "none") + "|" + (pl.뒤단계 == null ? "null" : pl.뒤단계.length ? "has" : "empty") + "|" + (r && r.예상초 != null ? "rt" : "nort"); };
const byKind = new Map();
for (const id of H.sceneIds("K1")) { const k = kindOf(H.scene(id)); if (!byKind.has(k)) byKind.set(k, []); byKind.get(k).push(id); }
const ids = new Set(["K1-063", "K1-103"]);
for (const [, list] of [...byKind.entries()].sort()) for (const id of list.slice(0, 2)) ids.add(id);
const scenes = [];
for (const id of [...ids].sort()) {
  const s = H.scene(id), yf = H.buildBody(id, { ...H.VARIANTS.P7b, order: "yes_first" }), nf = H.buildBody(id, { ...H.VARIANTS.P7b, order: "no_first" });
  scenes.push({ id, kind: kindOf(s), scene: H.sceneForModel(s), yesFirst: yf.bodyText, noFirstSha256: sha(Buffer.from(nf.bodyText, "utf8")), noFirstLength: nf.bodyText.length });
}
const model = JSON.parse(scenes[0].yesFirst).model;
const out = JSON.stringify({ _about: "made by Tools/core-tests/craftask-fixture.mjs from the craft simulation's k1 folder: P7b bodies of yn-harness.mjs buildBody (do not edit)", model, sources, scenes }, null, 1) + "\n";
const file = path.join(path.dirname(fileURLToPath(import.meta.url)), "fixtures", "craftask", "k1-p7b.json");
if (check) {
  const old = fs.existsSync(file) ? fs.readFileSync(file, "utf8") : "";
  if (old === out) { console.log("FIXTURE CHECK OK"); process.exit(0); }
  const was = old ? JSON.parse(old).sources || {} : {};
  console.log("FIXTURE CHECK DIFFERS; simulation files changed: " + (Object.keys(sources).filter(k => was[k] !== sources[k]).join(", ") || "(none — the selection or the code here)"));
  process.exit(1);
}
fs.mkdirSync(path.dirname(file), { recursive: true }); fs.writeFileSync(file, out);
console.log(`→ ${file}: ${scenes.length} scenes (${scenes.map(s => s.id).join(" ")}), ${out.length} chars`);
