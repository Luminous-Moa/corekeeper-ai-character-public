// judge-run.mjs end to end with a fake CLI (기지범위LLM S3): a synthetic area-input v1 case → the C# prompt (--base-area-prep) →
// /v1/judge on a bridge started for the run → answers read and scored by the C# rules (--base-area-score) against a truth file
// of marked tiles; a text-only case kept unscored; the live port refused; and the parity of the bridge's JSON reading
// (judge.mjs oneObject) with the C# reading (AIBaseAreaRules.Check) on the same texts. No real CLI, no game.
// Run: node test/judge-run.test.mjs   (needs dotnet; builds Tools/core-tests once; bridges on free ports: --start-bridge 0, basearea2 2026-11-15 — were the fixed 8395 · 8394 · 8393, met by runs in other worktrees)
import fs from 'node:fs';
import path from 'node:path';
import { mkTemp } from '../../test-tmp.mjs';
import { fileURLToPath } from 'node:url';
import { main, parseArgs, startBridge } from '../judge-run.mjs';
import { oneObject } from '../judge.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const KG = process.env.KG_DATA || path.resolve(HERE, '..', '..', 'knowledge', 'data');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

const T = mkTemp('judge-run-');
process.env.AI_BRIDGE_HOME = T;
fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({ aiPlayers: path.join(T, 'AIPlayers'), kgData: KG, promptSelect: false }));

// ---- a synthetic area-input v1 (r=20): room A with a workbench, a door east to a storage with a chest, a door north to a cave
// that reaches the window's edges
function areaInput() {
  const r = 20, n = 2 * r + 1, lo = -r;
  const g = Array.from({ length: n }, () => Array(n).fill('#'));
  const set = (x, y, c) => { g[n - 1 - (y - lo)][x - lo] = c; };
  const fill = (x0, y0, x1, y1, c) => { for (let x = x0; x <= x1; x++) for (let y = y0; y <= y1; y++) set(x, y, c); };
  fill(-4, -3, 4, 3, '.'); set(5, 0, 'D'); fill(6, -2, 9, 2, '.'); set(0, 4, 'D'); fill(-20, 5, 20, 20, '.');
  set(0, 2, 'O'); set(8, 0, 'O');
  return { v: 1, world: 'd'.repeat(32), base: { id: 'base', x: 0, y: 0 }, core: { x: 0, y: 0 }, host: null, lo: { x: lo, y: lo }, n, rows: g.map((row) => row.join('')), tilesets: {},
    objects: [{ id: 'WorkBench', kind: 'station', tiles: [[0, 2]], scene: false, claimed: false }, { id: 'WoodenChest', kind: 'chest', tiles: [[8, 0]], scene: false, claimed: false },
      { id: 'WoodDoor', kind: 'door', tiles: [[5, 0]], scene: false, claimed: false }, { id: 'WoodDoor', kind: 'door', tiles: [[0, 4]], scene: false, claimed: false }],
    scenes: [], unloaded: 0, source: 'test', unix: 0 };
}
const CASES = path.join(T, 'cases');
fs.mkdirSync(path.join(CASES, 'room'), { recursive: true });
fs.writeFileSync(path.join(CASES, 'room', 'area-input.json'), JSON.stringify(areaInput()));
fs.writeFileSync(path.join(CASES, 'room', 'truth.json'), JSON.stringify({ v: 1, tiles: [[0, 0], [8, 1]], note: 'the room and the storage' }));
fs.writeFileSync(path.join(CASES, 'room', 'notes.txt'), '동쪽 창고도 기지\n');
fs.mkdirSync(path.join(CASES, 'textonly'), { recursive: true });
fs.writeFileSync(path.join(CASES, 'textonly', 'prompt.txt'), 'A: 10칸 · @기지 지점\n답은 JSON 하나만\n');
fs.writeFileSync(path.join(CASES, 'textonly', 'meta.json'), JSON.stringify({ world: 'e'.repeat(32), base: { id: 'base', x: 1, y: 2 }, map_hash: 'abc', prompt_rev: 3 }));

// ---- the fake CLI: per member a fixed habit, read from the zone lines of the prompt
fs.writeFileSync(path.join(T, 'fake.mjs'), `
const count = {};
export default async function (member, brief, turn) {
  const n = count[member] = (count[member] || 0) + 1;
  const ids = [...turn.matchAll(/^([A-Za-z0-9]): \\d+칸/gm)].map((m) => m[1]);
  const store = (turn.match(/^([A-Za-z0-9]): [^\\n]*상자1/m) || [])[1];
  const j = (o) => ({ ok: true, text: typeof o === 'string' ? o : JSON.stringify(o), ms: 10 + n, detail: '', model: 'fake' });
  if (!ids.length) return j({ base: ['A'], why: 'text only' });
  if (member === 'claude') return j({ base: ['A', store], unsure: [], why: '방과 창고' + (turn.includes('동쪽 창고도 기지') ? ' (호스트 말 봄)' : '') });
  if (member === 'gpt') return n === 1 ? j('모르겠다') : j({ base: ['A'] });
  if (member === 'gemini') return j({ base: ids, why: '전부' });
  return j({ base: ['A', 3] });
}`);

// 1. the run
const OUT = path.join(T, 'out');
const sum = await main(['--cases', CASES, '--members', 'claude,gpt,gemini,grok', '--reps', '2', '--start-bridge', '0', '--fake', path.join(T, 'fake.mjs'), '--config', path.join(T, 'config.json'), '--out', OUT]);
const score = JSON.parse(fs.readFileSync(path.join(OUT, 'room', 'score.json'), 'utf8'));
const meta = JSON.parse(fs.readFileSync(path.join(OUT, 'room', 'meta.json'), 'utf8'));
const prompt = fs.readFileSync(path.join(OUT, 'room', 'prompt.txt'), 'utf8');
// 지도 판 3: 굴이 가둠 벽에서 끊김 — the cave no longer reaches the window's edge, so the store is the zone with the chest (its zone line)
const store = (prompt.match(/^([A-Za-z0-9]): [^\n]*상자1/m) || [])[1];
ok(prompt.startsWith('너는 Core Keeper') && prompt.includes('호스트가 남긴 말: 동쪽 창고도 기지') && meta.prompt_rev === 7 && /^[0-9a-f]{16}$/.test(meta.map_hash) && meta.zones.length === 3,
  `prep: the C# prompt (${prompt.length} chars, host note from notes.txt), meta with map_hash ${meta.map_hash}, prompt_rev ${meta.prompt_rev}, ${meta.zones.length} zones`);
const ans = fs.readFileSync(path.join(OUT, 'room', 'answers.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
ok(ans.length === 8 && ans.every((a) => a.map_hash === meta.map_hash && a.prompt_rev === 7 && !a.late) && ans.find((a) => a.member === 'claude').raw.includes('호스트 말 봄'),
  `answers.jsonl: 4 members × 2 repeats, each reply with the request's map_hash (none late)`);
const m = score.members;
ok(m.claude.zone_recall === 1 && m.claude.edge_recall === 1 && m.claude.false_tiles === 0 && m.claude.iou === 1 && m.claude.agree === 1 && m.claude.bad === 0 && m.claude.mode === `A,${store}`,
  `claude (room + storage, the store by its chest — 지도 판 3: 굴이 가둠 벽에서 끊김): edge_recall 1, false_tiles 0, zone_recall 1, iou 1, agree 1 (${JSON.stringify(m.claude)})`);
ok(m.gpt.bad === 1 && m.gpt.bad_rate === 0.5 && m.gpt.zone_recall === 0.5 && m.gpt.edge_recall < 1 && score.answers.find((a) => a.member === 'gpt' && a.rep === 1).next === 'AskAgain',
  `gpt (a bad answer, then the room alone): bad_rate 0.5, zone_recall 0.5, edge_recall ${m.gpt.edge_recall} — read by the C# Check (next AskAgain)`);
// 지도 판 3: 굴이 가둠 벽에서 끊김 — the cave cut at the enclosure wall is no wide zone: no '넓음' warning
ok(m.gemini.false_tiles > 100 && m.gemini.zone_precision < 1 && !score.answers.some((a) => a.member === 'gemini' && a.warnings.some((w) => w.startsWith('넓음'))),
  `gemini (every zone, the cave too; 지도 판 3: 굴이 가둠 벽에서 끊김): false_tiles ${m.gemini.false_tiles}, no 'wide' warning for the cut cave`);
ok(m.grok.zone_recall === 0.5 && score.answers.some((a) => a.member === 'grok' && a.warnings.some((w) => w.startsWith('숫자로 온'))),
  `grok ({"base":["A",3]}): the number read as id "3" (unknown here) with the C# warning, zone_recall ${m.grok.zone_recall}`);
ok(JSON.stringify(score.fallback.zones) === JSON.stringify(['A', store]) && score.fallback.metrics.edge_recall === 1 && score.truth.zones.length === 2,
  `the stand-in range beside them: ${JSON.stringify(score.fallback.zones)} edge_recall ${score.fallback.metrics.edge_recall}; truth by marked tiles ${JSON.stringify(score.truth.zones)}`);
const tAns = fs.readFileSync(path.join(OUT, 'textonly', 'answers.jsonl'), 'utf8').trim().split('\n');
ok(tAns.length === 8 && !fs.existsSync(path.join(OUT, 'textonly', 'score.json')) && sum.cases.find((c) => c.name === 'textonly').scored === false && fs.existsSync(path.join(OUT, 'summary.json')),
  'a text-only case (prompt.txt + meta.json) is sent and kept, not scored; summary.json written');
ok(fs.existsSync(path.join(OUT, 'bridge-logs', 'judge.jsonl')), 'the run\'s bridge logs are in <out>/bridge-logs');

// 2. the live port is refused
let refused = '';
try { parseArgs(['--cases', CASES, '--bridge', 'http://127.0.0.1:8331']); } catch (e) { refused = e.message; }
let refused2 = '';
try { parseArgs(['--cases', CASES, '--start-bridge', '8331']); } catch (e) { refused2 = e.message; }
ok(refused.includes('live bridge') && refused2.includes('live bridge') && parseArgs(['--cases', CASES, '--bridge', 'http://127.0.0.1:8331', '--allow-live']).allowLive, 'port 8331 (the live bridge) is refused without --allow-live');

// 3. parity: the bridge's reading (oneObject) and the C# reading (json_ok of --base-area-score) on the same texts
const RAWS = ['{"base":["A"]}', '```json\n{"base":["A"],"why":"x"}\n```', '구역 {A}만 기지다. {"base":["A"]}', '{"base":["A"]} 아니, {"base":["B"]}', '{"base":["A"] "unsure":[]}',
  '{"base":["A",],"why":"x"}', '그냥 A', '{"base":["A"],"why":"탭\there"}', '{"base":[3]}', '{"base":["A"],"why":"중괄호 } 하나"}', '{}', '[{"base":["A"]}]', '{"base":["A"],"n":-1.5e2,"t":true,"z":null}', ' ',
  // 검수 S3 반영: a 4137-char answer (the JSON at the end), a cut \u (both refuse: C#'s error "" is no JSON in the score)
  '생각: ' + '가'.repeat(4104) + ' {"base":["A"],"why":"방과 창고"}', '{"base":["A"],"why":"\\u12"}'];
// known mismatches (검수 S3 낮음 1): JSON.parse is stricter than the mod's ExpJson — the bridge says parse, the mod (C#, THE reading)
// reads them. Kept apart: the score must take them as the C# does.
const KNOWN = ['{"base":["A"],"why":"\\q esc"}', '{"base":["A"],"n":01}'];
fs.writeFileSync(path.join(T, 'fake-parity.mjs'), `const RAWS = ${JSON.stringify([...RAWS, ...KNOWN])}; let i = 0;
export default async function () { const t = RAWS[i++ % RAWS.length]; return { ok: true, text: t, ms: 1, detail: '' }; }`);
const OUT2 = path.join(T, 'out2');
await main(['--cases', path.join(CASES, 'room'), '--members', 'claude', '--reps', String(RAWS.length + KNOWN.length), '--start-bridge', '0', '--fake', path.join(T, 'fake-parity.mjs'), '--config', path.join(T, 'config.json'), '--out', OUT2]);
const s2 = JSON.parse(fs.readFileSync(path.join(OUT2, 'room', 'score.json'), 'utf8'));
const a2 = fs.readFileSync(path.join(OUT2, 'room', 'answers.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
const diff = [];
for (let i = 0; i < RAWS.length; i++) {
  const js = oneObject(a2[i].raw).obj !== null, cs = s2.answers[i].json_ok;
  if (js !== cs) diff.push(`#${i} ${JSON.stringify(RAWS[i]).slice(0, 60)}: js ${js} c# ${cs}`);
}
const long = a2[RAWS.length - 2], longScore = s2.answers[RAWS.length - 2], cut = s2.answers[RAWS.length - 1];
ok(a2.length === RAWS.length + KNOWN.length && diff.length === 0, `parity on ${RAWS.length} texts: the bridge's one-object reading = the C# reading${diff.length ? ' — ' + diff.join('; ') : ''}`);
ok(long.raw.length === 4137 && long.ok && longScore.ok && longScore.json_ok && longScore.next === 'Accept' && cut.json_ok === false && !cut.ok && cut.next === 'AskAgain',
  `the 4137-char answer comes whole to the C# reading (Accept); a cut \\u is no JSON in the score (json_ok ${cut.json_ok}, C# error "${cut.error}")`);
const known = KNOWN.map((t, k) => ({ t, js: oneObject(a2[RAWS.length + k].raw).obj !== null, bridge: a2[RAWS.length + k].error, cs: s2.answers[RAWS.length + k] }));
ok(known.every((x) => !x.js && x.bridge === 'parse' && x.cs.ok && x.cs.json_ok && x.cs.next === 'Accept'),
  `known mismatches (the C# reading is the one): ${known.map((x) => `${x.t} bridge ${x.bridge}, C# ${x.cs.next}`).join('; ')}`);

// 4. the score's classes (검수 S3 반영 낮음 3): a call error with text left is a failed call, not a bad answer; a late answer too
const A3 = path.join(T, 'answers3.jsonl');
fs.writeFileSync(A3, [
  { case: 'room', member: 'x', rep: 1, status: 200, ok: false, error: 'timeout', raw: '{"base":["A"]}' },
  { case: 'room', member: 'x', rep: 2, status: 200, ok: true, error: null, raw: '{"base":["A"]}', late: true },
  { case: 'room', member: 'x', rep: 3, status: 200, ok: false, error: 'interrupted', raw: '' },
  { case: 'room', member: 'x', rep: 4, status: 200, ok: false, error: 'parse', raw: '모름' },
  { case: 'room', member: 'x', rep: 5, status: 200, ok: true, error: null, raw: '{"base":["A"]}' },
].map((o) => JSON.stringify(o)).join('\n') + '\n');
const { spawnSync } = await import('node:child_process');
const sc = spawnSync('dotnet', ['run', '-c', 'Release', '--no-build', '--project', path.resolve(HERE, '..', '..', 'core-tests'), '--', '--base-area-score', path.join(CASES, 'room', 'area-input.json'), A3, '-', path.join(T, 'score3.json')], { encoding: 'utf8', windowsHide: true });
const s3 = sc.status === 0 ? JSON.parse(fs.readFileSync(path.join(T, 'score3.json'), 'utf8')) : null;
ok(s3 && s3.members.x.n === 5 && s3.members.x.call_failed === 3 && s3.members.x.bad === 1 && s3.answers[1].next === 'Late' && s3.answers[0].next === 'CallFailed' && s3.answers[4].ok,
  `score classes: timeout / interrupted with text left and a late answer are failed calls (${s3?.members.x.call_failed}), a parse with raw is a bad answer (${s3?.members.x.bad})`, sc.stdout + sc.stderr);

// 5. 기지 설계 ①단계 B6: --kind base_plan | farm_plan on the B6 cases (fixtures/baseplan/b6) — the C# prompt, a bad first answer
//    asked again with the C# retry prompt, the second read to Accept; farm_plan read by AIFarmPlanRules; --max-calls stops
const B6 = path.resolve(HERE, '..', '..', 'core-tests', 'fixtures', 'baseplan', 'b6');
fs.writeFileSync(path.join(T, 'fake-plan.mjs'), `
const GOOD = {"zones":[{"id":"craft","kind":"craft","rects":[[-3,0,-1,2]]},{"id":"store","kind":"store","rects":[[2,1,3,2]]},{"id":"farm1","kind":"farm","rects":[[-3,-3,3,-2],[-3,-8,3,-4]]},{"id":"path1","kind":"path","rects":[[0,-1,0,2]]}],"slots":[],"digs":[{"for":"farm1","rects":[[-3,-8,3,-4]]}],"keep":false,"why":"t"};
export default async function (member, brief, turn) {
  const j = (o) => ({ ok: true, text: typeof o === 'string' ? o : JSON.stringify(o), ms: 3, detail: '', model: 'fake', usage: { input: turn.length, cached: 0, output: 40, reasoning: 0 } });
  if (turn.includes('[씨앗]')) return j({ crops: [{ seed: 'HeartBerrySeed', tiles: 16, why: '체력' }, { seed: 'Nope', tiles: 3 }], keep_seeds: ['BombPepperSeed'], why: 't' });
  if (turn.includes('[2턴]')) return j({ confirm: true });   // 3판 2.2: turn 2 confirmed
  if (turn.includes('[앞 답을 읽지 못함')) return j(turn.includes('- digs:') ? GOOD : { ...GOOD, digs: [] });
  return j('구역은 남쪽에 밭을 둔다');
}`);
const OUT5 = path.join(T, 'out5');
const sp = await main(['--kind', 'base_plan', '--cases', B6, '--members', 'claude', '--reps', '1', '--start-bridge', '0', '--fake', path.join(T, 'fake-plan.mjs'), '--config', path.join(T, 'config.json'), '--out', OUT5]);
const n1 = sp.cases.find((c) => c.name === 'syn-narrow1');
const a5 = fs.readFileSync(path.join(OUT5, 'syn-narrow1', 'answers.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
const retry = fs.readFileSync(path.join(OUT5, 'syn-narrow1', 'claude-r1-a2', 'prompt.txt'), 'utf8');
// 기지 설계 3판 2.2: the GOOD answer has warnings of its own (no rows) → taken in part and asked turn 2 (the fake confirms: Close)
const t2p = fs.readFileSync(path.join(OUT5, 'syn-narrow1', 'claude-r1-a2-t2', 'prompt.txt'), 'utf8');
ok(sp.kind === 'base_plan' && sp.cases.length === 6 && !sp.cases.some((c) => c.name === 'farm-1') && a5.length === 3 && a5[0].result === 'AskAgain' && a5[0].asked === 1 && a5[1].asked === 2 && a5[1].result === 'Accept' && a5[1].next === 'AcceptThenAsk'
   && a5[2].turn === 2 && a5[2].next === 'Close' && t2p.includes('[2턴]') && t2p.includes('[결과 지도]') && a5.every((a) => a.effort === 'high')
   && retry.includes('[앞 답을 읽지 못함: JSON 객체가 아님] [답 형식]대로 JSON 하나만 쓴다.') && a5[0].prompt_chars < retry.length,
  `base_plan (3판): the 6 base_plan cases only; a bad answer → AskAgain → the C# retry prompt asked → Accept with warnings → turn 2 (confirm: Close); the effort of each call high (${a5.map((a) => a.next || a.result).join(' → ')})`);
ok(n1 && n1.n === 1 && n1.accept === 1 && n1.strict === 1 && n1.overlay === false && sp.cases.find((c) => c.name === 's2-bed').strict === 1 && n1.accept_first === 0 && n1.accept_second === 1 && n1.path_fail === 0 && n1.with_digs === 1 && n1.farm_ok === 1 && n1.calls === 3 && n1.turn2 === 1 && n1.turn2_close === 1 && n1.accept_now === 0 && n1.tokens_in > 0
   && fs.readFileSync(path.join(OUT5, 'syn-narrow1', 'claude-r1-a2', 'picture.txt'), 'utf8').includes('[검사 뒤 채운 자리]') && sp.calls === 18,
  `base_plan summary: accept after ask again, strict pass counted apart (3판: the fake's narrow answer on s2-bed is now taken whole — no store 20, no must zones), no overlay flagged, path walked, digs, farm room ≥ plan, a picture per answer, ${sp.calls} calls in all (6 cases × 3: ask again, turn 2)`);
const OUT6 = path.join(T, 'out6');
const sf = await main(['--kind', 'farm_plan', '--cases', B6, '--members', 'claude', '--reps', '2', '--start-bridge', '0', '--fake', path.join(T, 'fake-plan.mjs'), '--config', path.join(T, 'config.json'), '--out', OUT6]);
const f1 = sf.cases[0];
const v6 = JSON.parse(fs.readFileSync(path.join(OUT6, 'farm-1', 'claude-r1-a1', 'verdict.json'), 'utf8'));
ok(sf.cases.length === 1 && f1.name === 'farm-1' && f1.accept === 2 && f1.not_all === 2 && JSON.stringify(f1.totals) === '[16,16]' && v6.warnings.some((w) => w.includes("모르는 씨앗 'Nope'")) && JSON.stringify(v6.keep_seeds) === '["BombPepperSeed"]',
  `farm_plan: read by AIFarmPlanRules (an unknown seed dropped, keep_seeds kept), not every seed planted (${JSON.stringify(f1.crops)})`);
const OUT7 = path.join(T, 'out7');
const sm = await main(['--kind', 'base_plan', '--cases', B6, '--members', 'claude', '--reps', '1', '--start-bridge', '0', '--fake', path.join(T, 'fake-plan.mjs'), '--config', path.join(T, 'config.json'), '--out', OUT7, '--max-calls', '3']);
let badKind = ''; try { parseArgs(['--cases', B6, '--start-bridge', '0', '--kind', 'plan']); } catch (e) { badKind = e.message; }
ok(sm.calls === 3 && sm.stopped && sm.cases.length === 2 && badKind.includes('--kind must be'), `--max-calls 3 stops after 3 calls (${sm.cases.map((c) => c.name + ':' + c.calls).join(', ')}); an unknown --kind refused`);

// 6b. 기지 설계 ②단계 N4: --kind base_plan on the near · move cases (fixtures/baseplan/b2) — rev 3, the moves read and summed
const B2 = path.resolve(HERE, '..', '..', 'core-tests', 'fixtures', 'baseplan', 'b2');
fs.writeFileSync(path.join(T, 'fake-move.mjs'), `
export default async function (member, brief, turn) {
  const j = (o) => ({ ok: true, text: JSON.stringify(o), ms: 3, detail: '', model: 'fake', usage: { input: turn.length, cached: 0, output: 40, reasoning: 0 } });
  return j({"zones":[{"id":"craft","kind":"craft","rects":[[-12,2,-3,8]]},{"id":"store","kind":"store","rects":[[3,2,12,8]]},{"id":"farm1","kind":"farm","rects":[[-12,-8,12,-3]]},{"id":"path1","kind":"path","rects":[[-12,-1,12,1]]}],"slots":[],"digs":[],
    "rows":[{"zone":"craft","kind":"make","from":[-11,8],"to":[-6,8],"front":"S"},{"zone":"craft","kind":"smelt","from":[-11,3],"to":[-9,3],"front":"N"},{"zone":"craft","kind":"cook","from":[-5,3],"to":[-4,3],"front":"N"},{"zone":"store","kind":"chest","from":[4,8],"to":[10,8],"front":"S"}],
    "moves":[{"n":1,"to":"craft","why":"a"},{"n":6,"why":"b"},{"n":3,"why":"c"},{"n":2,"why":"d"}],"keep":false,"why":"t"});
}`);
const OUT8 = path.join(T, 'out8');
const s8 = await main(['--kind', 'base_plan', '--cases', path.join(B2, 'b2-scatter'), '--members', 'claude', '--reps', '1', '--start-bridge', '0', '--fake', path.join(T, 'fake-move.mjs'), '--config', path.join(T, 'config.json'), '--out', OUT8]);
const c8 = s8.cases[0];
const v8 = JSON.parse(fs.readFileSync(path.join(OUT8, 'b2-scatter', 'claude-r1-a1', 'verdict.json'), 'utf8'));
ok(c8.prompt_rev === 4 && c8.accept === 1 && c8.moves === 3 && c8.moves_max === 3 && c8.moves_blocked === 1 && c8.moves_not_misfit === 0 && v8.near === undefined && v8.move === true && v8.rows === 4
   && v8.moves.map((m) => m.item).join(',') === 'Furnace,WoodenWorkBench,CookingPot' && v8.moves.every((m) => m.misfit),
  `base_plan N4 (3판 rev 4): the moves kept on row tiles (three, each from a line not fitting the design), the full chest's move dropped as blocked — ${c8.moves_items}`);

// 7. M1 (review-s4-moat.md): the port the bridge GOT is checked — the live one is never kept (with 0: started again; a fixed port: refused)
{
  const bo = { startPort: 0, members: ['claude'], fake: path.join(T, 'fake.mjs'), config: path.join(T, 'config.json') };
  const OUT8 = path.join(T, 'out8'); fs.mkdirSync(OUT8, { recursive: true });
  const seen = [];
  const b = await startBridge({ ...bo, isLive: (p) => { seen.push(p); return seen.length === 1; } }, OUT8);
  const got = +new URL(b.url).port; b.child.kill();
  let all = ''; try { await startBridge({ ...bo, isLive: () => true }, OUT8, 2); } catch (e) { all = e.message; }
  let fixed = ''; try { await startBridge({ ...bo, startPort: seen[0], isLive: (p) => p === seen[0] }, OUT8); } catch (e) { fixed = e.message; }
  ok(seen.length === 2 && got === seen[1] && got !== seen[0] && all.includes('live bridge') && all.includes('2 tries') && fixed.includes('live bridge') && !fixed.includes('tries'),
    `a got live port: with 0 the bridge is started again (${seen.join(' → ')}), still live after 2 tries refused; a fixed live port refused at once`);
}

console.log(fails === 0 ? `ALL ${checks} CHECKS OK` : `FAILED ${fails} of ${checks}`);
process.exit(fails ? 1 : 0);
