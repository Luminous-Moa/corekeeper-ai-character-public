// gather-hand-fixture.mjs — the fixed input of core-tests GHR (채집 손 규칙, handrule-design.md 개정 3 6-1).
//   node Tools/core-tests/gather-hand-fixture.mjs <채집-celeris-시험\yn folder>            writes fixtures/gather-hand.tsv
//   node Tools/core-tests/gather-hand-fixture.mjs <yn folder> --check                    the file is what the sources make now
// What it holds, one line per scene of the yes / no test (common/scenes.json, 583 scenes):
//   - the scene's facts as the C# rules take them (the JS rules' own reading of a missing value kept: see Norm)
//   - the consensus label of the second test (analyze-hybrid.mjs: L1·L2 for the first scenes, M1·M2 for the new ones;
//     null when the two differ or one is 애매), train / test, and whether the second test scored it (pyes-hybrid H1)
//   - the JS answers: q1 = the first test's q1Rule with the values fitted on train (analyze.mjs: k 1, a 40, b ∞, phi 30,
//     hp 0.35, pick) — its answers are those of analyze-hybrid.mjs's rule() (1 → 2 → 4 → 3); q1d = the reference of the
//     line '미룸 ≥ 120초·못 얻음이면 예' — analyze-hybrid.mjs has no code of it (handrule-design-review-1 개정 3 확인, 고치면
//     좋음 2), so it is defined HERE: order 1 → 2 → 4 → 3b → 3 → 5, idle = defer when nothing was got (deferGot 0), no 3b when
//     something was got (the scene does not say when) or the scene has no defer; q2 = the first test's q2Rule (k 2, bag 1,
//     e 6, hp 0.4, t 20); q2n = q2 with the ore-count line of the second test (analyze-hybrid.mjs oreRule: 5 ores or more
//     → the limit + 10)
// The sources' sha256 are in the header; --check makes the file again and compares it byte for byte.
import fs from 'node:fs'; import path from 'node:path'; import crypto from 'node:crypto'; import { fileURLToPath } from 'node:url';
const HERE = path.dirname(fileURLToPath(import.meta.url));
const OUT = path.join(HERE, 'fixtures', 'gather-hand.tsv');
const YN = process.argv[2]; const CHECK = process.argv.includes('--check');
if (!YN || !fs.existsSync(path.join(YN, 'common', 'scenes.json'))) { console.error('usage: node gather-hand-fixture.mjs <yn folder> [--check]'); process.exit(2); }
const SRC = ['common/scenes.json', 'common/split.json', 'labels/L1.json', 'labels/L2.json', 'labels/M1.json', 'labels/M2.json', 'w-run/pyes-hybrid.json'];
const raw = Object.fromEntries(SRC.map(f => [f, fs.readFileSync(path.join(YN, f))]));
const J = f => JSON.parse(raw[f].toString('utf8'));
const scenes = J('common/scenes.json').scenes, split = J('common/split.json').scenes, H = J('w-run/pyes-hybrid.json');
const L1 = J('labels/L1.json').labels, L2 = J('labels/L2.json').labels, M1 = J('labels/M1.json').labels, M2 = J('labels/M2.json').labels;
const NEW = s => s.갈래 === '격자-미룸' || s.갈래 === '격자-광석수';
const lab = s => { const [a, b] = (NEW(s) ? [M1[s.id], M2[s.id]] : [L1[s.id], L2[s.id]]).map(x => x?.yes); return a && a === b && a !== '애매' ? (a === '예' ? 1 : 0) : null; };

// ---- the JS rules (copied from analyze.mjs / analyze-hybrid.mjs with their fitted values)
const near = f => f.newExit ?? (f.digNew != null ? f.digNew + 5 : Infinity), hpPct = f => f.hp / f.maxHp, aimed = f => f.enemies.filter(e => e.aim !== false).map(e => e.dist);
const Q1P = { k: 1, a: 40, b: 1e9, phi: 30, hp: 0.35, pick: true }, Q2P = { k: 2, bag: 1, e: 6, hp: 0.4, pick: false, t: 20 }, ORE = { n0: 5, x: 10 };
function q1Rule(f) { const p = Q1P, cost = f.remWalk + f.remWalls * p.k;
  if (p.pick && f.pickDur < f.remHits) return 0; if (cost <= p.a) return 1; if (near(f) <= p.phi) return 0; if (hpPct(f) < p.hp) return 0; return cost <= p.b ? 1 : 0; }
function q2Rule(f) { const p = Q2P; if (f.bagEmpty != null && f.bagEmpty <= p.bag) return 0; if (p.e && aimed(f).some(d => d <= p.e)) return 0; if (hpPct(f) < p.hp) return 0;
  if (p.pick && f.pickDur < (f.oreWalls + f.oreN) * 2) return 0; return f.detour + f.oreWalls * p.k <= p.t ? 1 : 0; }
// the 3b reference (defined here, see the head): 1 → 2 → 4 → 3b → 3 → 5
const idleOf = f => f.defer == null || (f.deferGot ?? 0) > 0 ? -1 : f.defer;
function q1Defer(f) { const cost = f.remWalk + f.remWalls;
  if (f.pickDur < f.remHits) return [0, '1']; if (cost <= 40) return [1, '2']; if (hpPct(f) < 0.35) return [0, '4'];
  const idle = idleOf(f); if (idle >= 120) return [1, '3b']; if (near(f) <= 30) return [0, '3']; return [1, '5']; }
function q2Ore(f) { const r = q2Rule(f); if (f.bagEmpty != null && f.bagEmpty <= 1 || aimed(f).some(d => d <= 6) || hpPct(f) < 0.4) return r;
  return f.detour + 2 * f.oreWalls <= 20 + ((f.oreN ?? 0) >= ORE.n0 ? ORE.x : 0) ? 1 : 0; }

// ---- the facts as the C# rules take them. Norm keeps the JS reading of a missing value: a null compares as 0, an
// undefined compares false (every key is there in this data; the check below proves the normalised facts give the same answers)
const num = (v, dflt) => v === undefined ? dflt : v === null ? 0 : v;
const head = ['id', 'q', 'group', 'split', 'lab', 'scored', 'pickDur', 'hits', 'cost', 'hp', 'maxHp', 'walkNew', 'digNew', 'idle', 'bagEmpty', 'aimed', 'extra', 'walls', 'oreSeen', 'js_q1', 'js_q1d', 'js_q1d_line', 'js_q2', 'js_q2n'];
const lines = []; let bad = 0;
for (const s of scenes) {
  const f = s.f, q = s.q, row = { id: s.id, q, group: s.갈래, split: split[s.id] ?? '-', lab: lab(s) ?? '-', scored: H.H1?.[s.id] ? 1 : 0 };
  if (q === 'Q1') {
    Object.assign(row, { pickDur: num(f.pickDur, -1), hits: num(f.remHits, -1), cost: f.remWalk + f.remWalls, hp: f.hp, maxHp: f.maxHp,
      walkNew: f.newExit ?? -1, digNew: f.digNew ?? -1, idle: idleOf(f), bagEmpty: '-', aimed: '-', extra: '-', walls: '-', oreSeen: '-' });
    const [d, dl] = q1Defer(f); Object.assign(row, { js_q1: q1Rule(f), js_q1d: d, js_q1d_line: dl, js_q2: '-', js_q2n: '-' });
    // the normalised facts give the same JS answers
    const g = { ...f, pickDur: row.pickDur < 0 ? undefined : row.pickDur, remHits: row.hits < 0 ? undefined : row.hits };
    if (q1Rule(g) !== row.js_q1) { bad++; console.error('normalised Q1 differs', s.id); }
  } else {
    const a = aimed(f);
    Object.assign(row, { pickDur: num(f.pickDur, -1), hits: '-', cost: '-', hp: f.hp, maxHp: f.maxHp, walkNew: '-', digNew: '-', idle: '-',
      bagEmpty: f.bagEmpty ?? -1, aimed: a.length ? Math.min(...a) : -1, extra: f.detour, walls: f.oreWalls, oreSeen: f.oreN ?? 0,
      js_q1: '-', js_q1d: '-', js_q1d_line: '-', js_q2: q2Rule(f), js_q2n: q2Ore(f) });
  }
  lines.push(head.map(k => String(row[k])).join('\t'));
}
const sha = SRC.map(f => `# sha256 ${crypto.createHash('sha256').update(raw[f]).digest('hex')} ${f}`);
const text = ['# gather-hand.tsv — made by Tools/core-tests/gather-hand-fixture.mjs (core-tests GHR); do not edit by hand', ...sha, head.join('\t'), ...lines].join('\n') + '\n';
if (bad) { console.error(`GATHER HAND FIXTURE FAILED: ${bad} scenes`); process.exit(1); }
if (CHECK) {
  const old = fs.existsSync(OUT) ? fs.readFileSync(OUT, 'utf8').replace(/\r\n/g, '\n') : '';   // a Windows checkout may have CRLF
  if (old === text) { console.log(`GATHER HAND FIXTURE CHECK OK: ${lines.length} scenes, the sources unchanged`); process.exit(0); }
  console.error('GATHER HAND FIXTURE CHECK FAILED: the sources make another file (run without --check to write it)'); process.exit(1);
}
fs.mkdirSync(path.dirname(OUT), { recursive: true }); fs.writeFileSync(OUT, text);
console.log(`wrote ${OUT}: ${lines.length} scenes`);
