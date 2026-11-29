// yesno-fixture.mjs — makes Tools/core-tests/fixtures/yesno/sim-bodies.json: request bodies made by the yes/no
// SIMULATION's own code (yn-harness.mjs buildBody + w-run/lib.mjs VARIANTS), with the parts each one was made from.
// core-tests YesNoTests builds the same requests with the game's Core/AIYesNoCore.cs (AIYesNoBody.Build) and compares
// them byte for byte (sha256 of the UTF-8 body; whole bodies for the first scene and the made-up texts).
// The wording is tried in the simulation and then used in the game, so the two must send the same text.
//
//   node Tools/core-tests/yesno-fixture.mjs <the combat simulation's yn folder> [<the craft simulation's k1 folder>]
//   (…/work/2026-11/2026-11-13-전투-celeris-시뮬/yn — it has common/yn-harness.mjs and w-run/lib.mjs;
//    …/work/2026-11/2026-11-13-제작-celeris-시뮬/k1 — it has yn-harness.mjs; without it the craft cases of the file are kept)
//   node Tools/core-tests/yesno-fixture.mjs --check <yn folder> [<k1 folder>]
//   compares instead of writing: "FIXTURE CHECK OK" (exit 0) when the simulation's code still makes the committed
//   file, else which simulation source files changed since the file was made (their sha256 is in the file, "sources")
//   and whether the bodies differ (exit 1). The simulation lives outside the repository, so core-tests never read it:
//   run this by hand when the simulation was touched.
// Run it again (without --check) when the simulation's assembly changed; the test then tells whether the game still
// matches. No call is made to the model and the API key is not read.
import fs from "node:fs"; import path from "node:path"; import crypto from "node:crypto"; import { fileURLToPath, pathToFileURL } from "node:url";
const check = process.argv[2] === "--check"; if (check) process.argv.splice(2, 1);
const yn = process.argv[2];
if (!yn) { console.error("usage: node yesno-fixture.mjs <yn folder of the simulation>"); process.exit(2); }
const H = await import(pathToFileURL(path.join(yn, "common", "yn-harness.mjs")).href);
const L = await import(pathToFileURL(path.join(yn, "w-run", "lib.mjs")).href);
const sha = t => crypto.createHash("sha256").update(Buffer.from(t, "utf8")).digest("hex");
// the simulation files the bodies come from (code and the data they read), by sha256
const sources = {};
const src = (name, f) => { if (fs.existsSync(f)) sources[name] = crypto.createHash("sha256").update(fs.readFileSync(f)).digest("hex"); };
for (const f of ["common/yn-harness.mjs", "w-run/lib.mjs", "common/scenes.json", "common/questions.json", "common/features.json"]) src("combat/" + f, path.join(yn, f));
if (process.argv[3]) for (const f of ["yn-harness.mjs", "scenes.json", "questions.json", "features.json"]) src("craft/" + f, path.join(process.argv[3], f));

// which optional parts of AIYesNoText a simulation variant uses
const PARTS = { P1: ["facts"], P2: [], P4: ["facts", "persona:대담"], P5: ["facts", "persona:조심"], P6: ["facts", "criterion"], P7a: ["facts", "summary"], P7b: ["facts", "summary", "criterion"] };
const scenes = {}, cases = [];
const qs = Object.keys(H.questions());
let firstScene = null;
for (const q of qs) {
  const ids = H.sceneIds(q); const pick = [ids[0], ids[Math.floor(ids.length / 2)]];
  for (const id of pick) {
    const s = H.scene(id), f = H.features(id), Q = H.questions()[q];
    firstScene ||= id;
    scenes[id] = { q, situation: H.render(s), question: s.질문, yes: Q.yes, no: Q.no, yesFact: L.FACT[q].yes(f), noFact: L.FACT[q].no(f), criterion: L.CRIT[q], summary: L.summary(s), personas: L.PERSONA };
    for (const [variant, parts] of Object.entries(PARTS)) for (const order of ["yes_first", "no_first"]) {
      const b = H.buildBody(id, { ...L.VARIANTS[variant], order });
      const c = { scene: id, variant, order, parts, sha256: sha(b.bodyText), length: b.bodyText.length };
      if (id === firstScene) c.body = b.bodyText;
      cases.push(c);
    }
  }
}
// made-up texts through the simulation's buildBody: what JSON.stringify does with quotes, backslashes, control
// characters, tabs, line ends, characters outside the BMP and a lone surrogate
const odd = [
  { situation: "첫 줄 \"따옴표\" \\ 역슬래시\n둘째 줄\t탭\r\n셋째 줄 \u0001\u001f\b\f 끝", question: "\"이것\"을 할 것인가?", yes: "한다 😀 /슬래시/", no: "안 한다   줄 구분자 \u007f", persona: "캐릭터 성격: \"조심\"스럽다\\", summary: "코드가 셈한 요약: 체력 10/100(10%).", criterion: "판단 기준: A이면 한다.\t아니면 안 한다." },
  { situation: "한 줄뿐인 상황 글", question: "갈 것인가?", yes: "간다.", no: "가지 않는다.", persona: "캐릭터 성격: 대담하다.", summary: "", criterion: "" },
  { situation: "외톨이 대리 문자 \ud83d 와 \ude00 끝\n", question: "할 것인가?", yes: "예", no: "아니오", persona: "", summary: "요약 줄", criterion: "" },
];
const made = [];
for (const t of odd) for (const order of ["yes_first", "no_first"]) {
  const withPersona = base => { if (!t.persona) return base; const A = base.split("\n"); A.splice(1, 0, t.persona); return A.join("\n"); };   // lib.mjs withPersona's way
  const input = withPersona(t.situation) + (t.summary ? "\n" + t.summary : "");                                                            // lib.mjs withSummary's way
  const instructions = H.defaultInstructions({ 질문: t.question }) + (t.criterion ? "\n" + t.criterion : "");                                // lib.mjs instrCrit's way
  const b = H.buildBody(firstScene, { input, instructions, yesText: t.yes, noText: t.no, order });
  made.push({ ...t, order, sha256: sha(b.bodyText), body: b.bodyText });
}
// the craft simulation (k1/yn-harness.mjs): the same frame, but its criterion follows the instructions after one space
const file = path.join(path.dirname(fileURLToPath(import.meta.url)), "fixtures", "yesno", "sim-bodies.json");
let craft = [];
if (process.argv[3]) {
  const K = await import(pathToFileURL(path.join(process.argv[3], "yn-harness.mjs")).href);
  const KP = { P2: [], P1: ["facts"], P6: ["facts", "criterion"], P7b: ["facts", "summary", "criterion"] };
  const ids = K.sceneIds();
  for (const id of [ids[0], ids[Math.floor(ids.length / 2)], ids[ids.length - 1]]) {
    const s = K.scene(id), v = K.sceneForModel(s), d = K.defaultYesNo(s);
    const parts = { situation: K.render(s), question: K.questionText(s), yes: d.yes, no: d.no, yesFact: K.yesFact(v), noFact: K.noFact(v), criterion: K.CRITERION, criterionJoin: " ", summary: K.summaryLine(v) };
    for (const [variant, use] of Object.entries(KP)) for (const order of ["yes_first", "no_first"]) {
      const b = K.buildBody(id, { ...K.VARIANTS[variant], order });
      craft.push({ scene: id, variant, order, parts: use, text: parts, sha256: sha(b.bodyText), body: b.bodyText });
    }
  }
} else if (fs.existsSync(file)) craft = JSON.parse(fs.readFileSync(file, "utf8")).craft || [];
const model = JSON.parse(cases[0].body).model;
const old = fs.existsSync(file) ? JSON.parse(fs.readFileSync(file, "utf8")) : null;
if (!process.argv[3] && old) for (const [k, v] of Object.entries(old.sources || {})) if (k.startsWith("craft/")) sources[k] = v;   // the craft cases were kept: so are their hashes
const out = { _: "made by Tools/core-tests/yesno-fixture.mjs from the yes/no simulations' own assembly (yn-harness.mjs buildBody, w-run/lib.mjs; k1/yn-harness.mjs); do not edit by hand", sources, model, scenes, cases, made, craft };
if (check) {
  if (!old) { console.log("FIXTURE CHECK FAILED: no committed file " + file); process.exit(1); }
  const changed = Object.keys(sources).filter(k => (old.sources || {})[k] !== sources[k]);
  const same = k => JSON.stringify(old[k]) === JSON.stringify(out[k]);
  const differ = ["model", "scenes", "cases", "made", "craft"].filter(k => !same(k));
  if (!changed.length && !differ.length) { console.log(`FIXTURE CHECK OK: ${Object.keys(sources).length} simulation source files unchanged, ${cases.length + made.length + craft.length} bodies the same`); process.exit(0); }
  console.log(`FIXTURE CHECK FAILED: simulation sources changed since the file was made: ${changed.join(", ") || "none"}; parts of the file that would differ: ${differ.join(", ") || "none (only data the bodies do not use changed)"}. Run without --check to remake it, then core-tests YN.`);
  process.exit(1);
}
fs.mkdirSync(path.dirname(file), { recursive: true });
// \b and \f are written as \u escapes (the test's small JSON reader knows \n \r \t \uXXXX only)
fs.writeFileSync(file, JSON.stringify(out, null, 1).replace(/\\\\|\\b|\\f/g, m => m === "\\b" ? "\\u0008" : m === "\\f" ? "\\u000c" : m) + "\n");
console.log(`${Object.keys(scenes).length} scenes, ${cases.length} cases, ${made.length} made-up, ${craft.length} craft → ${file}`);
