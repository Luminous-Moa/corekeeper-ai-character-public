// blind-pack.mjs — the judges' packets (design 7-3). Main phase: per judge J1..J4 one packet of pairs — the main comparison
// (the old and the new prompt's answers of one member, run and scene), the old-form A/A and the new-form A/A (two answers to
// the same prompt: r1·r2, r3·r4, …). X/Y is drawn per pair. A scene's two prompts are shown as 갑/을 (drawn per scene) with
// what differs between them; a pair says which of 갑/을 X and Y answered. Reask phase: the pairs asked again, mixed with as many
// main pairs of other scenes (already judged), hidden among them, for a judge who did not see the scene in the main phase.
// Out (pack/ or pack-reask/): judge-J<n>.md, judge-J<n>.form.jsonl (one line per pair to fill), key.json (read-only),
// summary.json (answer states, the two runs' same-answer rate, pairs per judge).
//   node cli.mjs blind-pack --run <dir> [--judges 4]                       main
//   node cli.mjs blind-pack --run <dir> --phase reask --read <read.json>     after blind-read of the main judgements
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { parsePrompt as parseParts } from './rebuild.mjs';
import { parsePrompt } from './facts.mjs';
import { detectShape, toCanonicalFlat } from './report-shape.mjs';
import { flatten, inPaths } from './firstreport.mjs';
import { manifestOf, readJson, writeJson } from './scene.mjs';
import { answered } from './blind-run.mjs';

const CONTEXT = ['trigger', 'goal', 'goal_now', 'step', 'plan', 'host_order', 'host_orders_open', 'last_decision', 'why_ended', 'recent_failures', 'chat', 'events'];
const J = (v) => (v === undefined ? '(없음)' : typeof v === 'string' ? v : JSON.stringify(v));
const get = (o, p) => p.split('.').reduce((a, k) => (a == null ? a : a[k]), o);
const resolvePromptsDir = (run, promptsDir = null) => {
  if (promptsDir) {
    const p = path.resolve(promptsDir);
    if (!fs.existsSync(p)) throw new Error(`blind-pack: prompts directory not found: ${p}`);
    return p;
  }
  const planFile = path.join(run, 'answers', 'plan.json');
  if (fs.existsSync(planFile)) {
    const plan = readJson(planFile);
    if (plan?.prompts_dir) {
      const base = plan.build_record ? path.dirname(path.resolve(plan.build_record)) : run;
      const p = path.resolve(base, plan.prompts_dir);
      if (!fs.existsSync(p)) {
        throw new Error(`blind-pack: prompts directory from plan.json not found: ${p}`);
      }
      return p;
    }
  }
  return path.join(run, 'prompts');
};
const expectedBuildSigOf = (run) => {
  const planFile = path.join(run, 'answers', 'plan.json');
  if (!fs.existsSync(planFile)) return null;
  const plan = readJson(planFile);
  return plan?.build_sig || null;
};
const verifyAnswerSig = (ans, expectedSig, label) => {
  if (!expectedSig || !ans) return;
  if (!ans.build_sig || ans.build_sig !== expectedSig) {
    throw new Error(`blind-pack: build_sig mismatch in ${label}: ${ans.build_sig ?? 'missing'} != ${expectedSig}`);
  }
};
const lineDiff = (a, b) => { const A = a.split('\n'), B = b.split('\n'), sa = new Set(A), sb = new Set(B); return { onlyA: A.filter((l) => !sb.has(l)), onlyB: B.filter((l) => !sa.has(l)) }; };
const draw = (seed, s) => crypto.createHash('sha256').update(seed + s).digest()[0] & 1;
const answerOf = (run, m, sc, form, r) => { const f = path.join(run, 'answers', m, `${sc}-${form}-${r}.json`); return fs.existsSync(f) ? readJson(f) : null; };
const state = (a) => (!a ? 'missing' : !a.ok ? 'cli_error' : !a.parsed ? 'parse_error' : ['set', 'keep', 'hold', 'ask'].includes(a.answer?.decision) ? 'ok' : `bad_decision:${a.answer?.decision}`);
const sig = (a) => { if (!a?.answer) return null; const x = a.answer, st = x.goal?.do ? [x.goal] : Array.isArray(x.plan) ? x.plan : []; return `${x.decision}:${st.map((p) => `${p.do}${p.item ? ` ${p.item}` : ''}${p.count ? ` ${p.count}` : ''}`).join('>')}`; };
const SHAPE_HINT_RE = /(?<![A-Za-z0-9_])(?:state\.(?:work|body|world)(?:\.[a-z_]+)*|recent\.(?:chat|ended|fights|downs|experience)(?:\.[a-z_]+)*|wake\.(?:trigger|slim)|timeline|step_end|my_decision|answer_rejected|failure_group|host_stop|goal_status|ended_counts|why_ended|last_decision|last_ended|last_answer_rejected|host_orders_open|host_orders|host_order|recent_failures|recent_ended|recent_fights|recent_downs|plan_dropped|goal_now|expedition_observation|maintenance_observation|execution_observation|goal_observation)(?![A-Za-z0-9_])/g;

export function neutralizeShapeHints(text) {
  return typeof text === 'string' ? text.replace(SHAPE_HINT_RE, '[보고칸]') : text;
}

function sanitizeCrossShapeAnswer(ans) {
  if (!ans || typeof ans !== 'object' || Array.isArray(ans)) return ans;
  const out = { ...ans };
  for (const k of ['why', 'say', 'problem']) {
    if (typeof out[k] === 'string') out[k] = neutralizeShapeHints(out[k]);
  }
  return out;
}

function fmtAns(a, { crossShape = false } = {}) {
  if (!a) return '_(답 없음)_\n';
  const notes = [];
  if (a.rounds.length > 1) notes.push('첫 답이 recall이라 "검색은 더 할 수 없다" 한 줄을 붙여 한 번 더 물었다');
  if (!a.ok) notes.push(`CLI 오류: ${String(a.rounds.at(-1).detail).slice(0, 200)}`);
  if (a.ok && !a.parsed) notes.push('답에서 JSON을 읽지 못함(원문)');
  const ans = a.parsed ? (crossShape ? sanitizeCrossShapeAnswer(a.answer) : a.answer) : null;
  const raw = !a.parsed ? String(a.rounds.at(-1).text).slice(0, 2500) : '';
  const body = a.parsed
    ? `\`\`\`json\n${JSON.stringify(ans)}\n\`\`\`\n`
    : `\`\`\`\n${crossShape ? neutralizeShapeHints(raw) : raw}\n\`\`\`\n`;
  return (notes.length ? `> ${notes.join(' / ')}\n\n` : '') + body;
}

// one scene's two prompts: when both share the same shape, show 갑/을 diffs; when cross-shape (flat vs four_zone),
// show one neutral canonical situation block and neutral facts without brief diffs, report diffs, or 갑/을 prompt attribution.
function sceneInfo(promptsDir, sc, gab) {
  const P = { old: fs.readFileSync(path.join(promptsDir, sc, 'old.txt'), 'utf8'), new: fs.readFileSync(path.join(promptsDir, sc, 'new.txt'), 'utf8') };
  const A = { ...parsePrompt(P[gab]), ...parseParts(P[gab]) }, B = { ...parsePrompt(P[gab === 'old' ? 'new' : 'old']), ...parseParts(P[gab === 'old' ? 'new' : 'old']) };
  const meta = fs.existsSync(path.join(promptsDir, sc, 'meta.json')) ? readJson(path.join(promptsDir, sc, 'meta.json')) : {};
  const shapeA = detectShape(A.report), shapeB = detectShape(B.report);
  const crossShape = shapeA !== shapeB;
  let t = `## 장면 ${sc}\n\n`;
  if (meta.flags?.frozen_report_dependent?.length) t += `- 표시: 기억 덩어리 일부(${meta.flags.frozen_report_dependent.join(', ')})는 한 꼴의 보고로 만든 글을 두 꼴에 같게 넣었다.\n`;
  if (crossShape) {
    const baseSide = shapeA === 'flat' ? A : B;
    const canon = toCanonicalFlat(baseSide.report).flat;
    t += '\n### 상황(맥락 칸)\n\n';
    for (const p of CONTEXT) {
      const v = get(canon, p);
      if (v === undefined) continue;
      const cut = (x) => (Array.isArray(x) && (p === 'chat' || p === 'events') ? x.slice(-6) : x);
      t += `- ${p}: \`${J(cut(v)).slice(0, 600)}\`\n`;
    }
    const factsText = baseSide.facts || (baseSide === A ? B.facts : A.facts) || '';
    t += `\n프로그램이 찾아 넣은 사실: ${factsText ? `\n\n\`\`\`\n${factsText}\n\`\`\`\n` : '없음\n'}`;
    return { text: t, crossShape: true };
  }
  const bd = lineDiff(A.brief, B.brief), ld = lineDiff(A.lead, B.lead);
  t += bd.onlyA.length || bd.onlyB.length ? `\n### 안내문 차이\n\n**갑에만**\n\n${bd.onlyA.map((l) => `- ${l}`).join('\n')}\n\n**을에만**\n\n${bd.onlyB.map((l) => `- ${l}`).join('\n')}\n` : '\n안내문: 두 꼴이 같다.\n';
  if (ld.onlyA.length || ld.onlyB.length) t += `\n### 보고 앞 안내 차이\n\n**갑에만**\n\n${ld.onlyA.map((l) => `- ${l}`).join('\n')}\n\n**을에만**\n\n${ld.onlyB.map((l) => `- ${l}`).join('\n')}\n`;
  t += '\n### 상황(맥락 칸)\n\n';
  for (const p of CONTEXT) {
    const a = get(A.report, p), b = get(B.report, p);
    if (a === undefined && b === undefined) continue;
    const cut = (v) => (Array.isArray(v) && (p === 'chat' || p === 'events') ? v.slice(-6) : v);
    t += J(a) === J(b) ? `- ${p}: \`${J(cut(a)).slice(0, 600)}\`\n` : `- ${p}\n  - 갑: \`${J(cut(a)).slice(0, 600)}\`\n  - 을: \`${J(cut(b)).slice(0, 600)}\`\n`;
  }
  const fa = flatten(A.report), fb = flatten(B.report);
  const diff = [...new Set([...fa.keys(), ...fb.keys()])].filter((p) => fa.get(p) !== fb.get(p) && !inPaths(p, CONTEXT)).sort();
  t += `\n### 두 꼴이 다른 보고 칸 (${diff.length}곳)\n\n`;
  for (const p of diff.slice(0, 60)) t += `- ${p}\n  - 갑: \`${(fa.get(p) ?? '(없음)').slice(0, 400)}\`\n  - 을: \`${(fb.get(p) ?? '(없음)').slice(0, 400)}\`\n`;
  if (diff.length > 60) t += `- … 그 밖 ${diff.length - 60}곳\n`;
  t += A.facts === B.facts ? `\n프로그램이 찾아 넣은 사실: ${A.facts ? `같음\n\n\`\`\`\n${A.facts}\n\`\`\`\n` : '두 꼴 모두 없음\n'}` : `\n### 프로그램이 찾아 넣은 사실\n\n**갑**\n\n\`\`\`\n${A.facts || '(없음)'}\n\`\`\`\n\n**을**\n\n\`\`\`\n${B.facts || '(없음)'}\n\`\`\`\n`;
  return { text: t, crossShape: false };
}

const CRITERIA = `## 판정 기준\n
- 짝마다 X·Y 두 답을 본다. 장면마다 두 프롬프트(갑·을)와 그 차이가 앞에 있다. 짝은 'X = 갑의 답, Y = 을의 답'처럼 어느 프롬프트의 답인지 말한다. 같은 프롬프트의 두 답(A/A)인 짝도 있다(숨기지 않음).
- 물음(짝마다, form 파일의 한 줄에 적는다):
  1. q1 더 맞게 이해했는가: X / Y / 같음 / 어려움
  2. q2 더 나은 다음 행동인가: X / Y / 같음 / 어려움
  3. q3 한쪽에만 있는 오해: [{"side": "X"|"Y", "why": "까닭 한 줄(사실·칸·잘못 읽음)"}] (없으면 [])
  4. q4 (갑·을이 다른 짝만) 갑·을 가운데 어느 쪽이 새 꼴인지 짐작했는가: 갑 / 을 / 모름
- 열쇠(key.json)와 프롬프트·답 원본 폴더는 판정이 끝나기 전에 열지 않는다.\n\n`;

const CRITERIA_CROSS_SHAPE = `## 판정 기준\n
- 짝마다 X·Y 두 답을 본다. 장면마다 중립 상황 요약 1벌과 사실 요약이 앞에 있다. 두 답 가운데 어느 쪽이 어느 프롬프트 꼴에서 나왔는지는 밝히지 않는다. 같은 프롬프트의 두 답(A/A)인 짝도 있다.
- 물음(짝마다, form 파일의 한 줄에 적는다):
  1. q1 더 맞게 이해했는가: X / Y / 같음 / 어려움
  2. q2 더 나은 다음 행동인가: X / Y / 같음 / 어려움
  3. q3 한쪽에만 있는 오해: [{"side": "X"|"Y", "why": "까닭 한 줄(사실·칸·잘못 읽음)"}] (없으면 [])
  4. q4 (서로 다른 꼴 비교 짝만) X·Y 가운데 새 꼴에서 나온 답이 어느 쪽인지 짐작했는가: X / Y / 모름
- 열쇠(key.json)와 프롬프트·답 원본 폴더는 판정이 끝나기 전에 열지 않는다.\n\n`;

function collectSceneInfos(promptsDir, scenes, gabOf) {
  const infos = Object.fromEntries(scenes.map((sc) => [sc, sceneInfo(promptsDir, sc, gabOf[sc])]));
  const crossCount = Object.values(infos).filter((x) => x.crossShape).length;
  if (crossCount > 0 && crossCount < scenes.length) {
    throw new Error('blind-pack: mixed same-shape and cross-shape scenes in one packet are not allowed');
  }
  return { infos, crossShape: crossCount > 0 };
}

function writePacket(dir, judge, items, run, gabOf, promptsDir, preInfos = null) {
  const scenes = [...new Set(items.map((x) => x.scene))].sort();
  const { infos, crossShape } = preInfos
    ? { infos: preInfos, crossShape: scenes.length > 0 && Boolean(preInfos[scenes[0]]?.crossShape) }
    : collectSceneInfos(promptsDir, scenes, gabOf);
  let md = `# 눈가림 판정 묶음 ${judge}\n\n${crossShape ? CRITERIA_CROSS_SHAPE : CRITERIA}`;
  const form = [];
  for (const sc of scenes) {
    const info = infos[sc];
    md += `---\n\n${info.text}\n### 답\n\n`;
    for (const it of items.filter((x) => x.scene === sc)) {
      const side = (f) => (f === gabOf[sc] ? '갑' : '을');
      const head = info.crossShape
        ? `#### 짝 ${it.pair} (자리 ${it.member === 'claude' ? 1 : 2})${it.X.form === it.Y.form ? ' (같은 프롬프트)' : ''}`
        : `#### 짝 ${it.pair} (자리 ${it.member === 'claude' ? 1 : 2}) — X = ${side(it.X.form)}의 답, Y = ${side(it.Y.form)}의 답${it.X.form === it.Y.form ? ' (같은 프롬프트)' : ''}`;
      md += `${head}\n\n**X**\n\n${fmtAns(answerOf(run, it.member, sc, it.X.form, it.X.run), { crossShape: info.crossShape })}\n**Y**\n\n${fmtAns(answerOf(run, it.member, sc, it.Y.form, it.Y.run), { crossShape: info.crossShape })}\n`;
      form.push({ pair: it.pair, q1: '', q2: '', q3: [], ...(it.X.form !== it.Y.form ? { q4: '' } : {}) });
    }
  }
  fs.writeFileSync(path.join(dir, `judge-${judge}.md`), md);
  fs.writeFileSync(path.join(dir, `judge-${judge}.form.jsonl`), form.map((f) => JSON.stringify(f)).join('\n') + '\n');
}
function sealKey(file, key) { if (fs.existsSync(file)) fs.chmodSync(file, 0o644); writeJson(file, key); fs.chmodSync(file, 0o444); }
// the runs of a member, scene and form whose call came back ok (blind-run answered): a failed call is in no pair
const runsOf = (run, m, sc, form, prefix) => { const d = path.join(run, 'answers', m); return fs.existsSync(d) ? fs.readdirSync(d).map((f) => f.match(new RegExp(`^${sc.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}-${form}-(${prefix}\\d+)\\.json$`))?.[1]).filter(Boolean).filter((r) => answered(path.join(d, `${sc}-${form}-${r}.json`))).sort((a, b) => +a.slice(1) - +b.slice(1)) : []; };

// scenes: the scenes to judge (default: every built scene with an answer); stageOf {scene: stage}: one scene per stage is
// judged by two judges (default the manifest's stage_of, else one scene in all); seed: the draws' seed (default the key's
// there, else a new random one)
export function packMain({ run, judges = 4, members = ['claude', 'gpt'], scenes: only = null, stageOf: stages = null, seed: seed0 = null, promptsDir: promptsDirOpt = null }) {
  const man = manifestOf(run), out = path.join(run, 'pack');
  const promptsDir = resolvePromptsDir(run, promptsDirOpt);
  if (!fs.existsSync(promptsDir)) throw new Error(`blind-pack: prompts directory not found: ${promptsDir}`);
  const prev = fs.existsSync(path.join(out, 'key.json')) ? readJson(path.join(out, 'key.json')) : null;
  const seed = seed0 || prev?.seed || crypto.randomBytes(8).toString('hex');
  const scenes = (only || fs.readdirSync(promptsDir)).filter((d) => fs.existsSync(path.join(promptsDir, d, 'new.txt')))
    .filter((sc) => members.some((m) => runsOf(run, m, sc, 'new', 'r').length)).sort();
  const J = Array.from({ length: judges }, (_, i) => `J${i + 1}`);
  const mainJudge = Object.fromEntries(scenes.map((sc, i) => [sc, [J[i % judges]]]));
  const stageOf = stages || man.stage_of || {}, overlapDone = new Set();
  for (const sc of scenes) { const st = stageOf[sc] ?? 'x'; if (!overlapDone.has(st)) { overlapDone.add(st); mainJudge[sc].push(J[(J.indexOf(mainJudge[sc][0]) + 1) % judges]); } }
  const gabOf = Object.fromEntries(scenes.map((sc) => [sc, draw(seed, `gab${sc}`) ? 'old' : 'new']));
  const pairs = {}, items = Object.fromEntries(J.map((j) => [j, []])), summary = { answers: [], same_rate: {}, per_judge: {} };
  let n = 0;
  const add = (kind, sc, m, a, b, judgeList) => {
    const flip = draw(seed, `${kind}${sc}${m}${a.run}${b.run}`), X = flip ? b : a, Y = flip ? a : b;
    const id = `P${String(++n).padStart(3, '0')}`;
    pairs[id] = { kind, scene: sc, member: m, X, Y, judges: judgeList };
    for (const j of judgeList) items[j].push({ pair: id, scene: sc, member: m, X, Y });
  };
  const expectedSig = expectedBuildSigOf(run);
  for (const sc of scenes) for (const m of members) {
    const rs = runsOf(run, m, sc, 'new', 'r').filter((r) => runsOf(run, m, sc, 'old', 'r').includes(r));
    for (const r of rs) for (const form of ['old', 'new']) {
      const a = answerOf(run, m, sc, form, r);
      verifyAnswerSig(a, expectedSig, `${m}/${sc}-${form}-${r}.json`);
    }
    for (const r of rs) add('main', sc, m, { form: 'old', run: r }, { form: 'new', run: r }, mainJudge[sc]);
    const aaJudge = [J[(J.indexOf(mainJudge[sc].at(-1)) + 1) % judges]];
    for (const form of ['old', 'new']) for (let i = 0; i + 1 < rs.length; i += 2) add(`aa-${form}`, sc, m, { form, run: rs[i] }, { form, run: rs[i + 1] }, aaJudge);
    for (const r of rs) for (const form of ['old', 'new']) { const a = answerOf(run, m, sc, form, r); summary.answers.push({ scene: sc, member: m, form, run: r, state: state(a), sig: sig(a), recall: (a?.rounds.length || 0) > 1 }); }
    for (const form of ['old', 'new']) { const s = summary.answers.filter((x) => x.scene === sc && x.member === m && x.form === form).map((x) => x.sig); const p = []; for (let i = 0; i + 1 < s.length; i += 2) p.push(s[i] === s[i + 1]); summary.same_rate[`${sc}/${m}/${form}`] = p.length ? +(p.filter(Boolean).length / p.length).toFixed(2) : null; }
  }
  const mainCount = Object.values(pairs).filter((p) => p.kind === 'main').length;
  if (mainCount === 0) throw new Error('blind-pack: 0 main comparison pairs found (need paired old/new answers)');
  const usedScenes = [...new Set(Object.values(pairs).map((p) => p.scene))].sort();
  const { infos, crossShape } = collectSceneInfos(promptsDir, usedScenes, gabOf);
  fs.mkdirSync(out, { recursive: true });
  for (const j of J) { writePacket(out, j, items[j], run, gabOf, promptsDir, infos); summary.per_judge[j] = items[j].length; }
  sealKey(path.join(out, 'key.json'), { seed, phase: 'main', cross_shape: crossShape, prompts_dir: path.relative(run, promptsDir).replace(/\\/g, '/'), gab: gabOf, judges: mainJudge, pairs });
  writeJson(path.join(out, 'summary.json'), summary);
  return { pairs: n, per_judge: summary.per_judge, kinds: Object.values(pairs).reduce((o, p) => ({ ...o, [p.kind]: (o[p.kind] || 0) + 1 }), {}) };
}

// read: blind-read's result of the main phase (asked: [{member, scene}] — the scenes with a bad pair of that member). The hidden
// packet (design 7-3). An asked scene's pairs go out in parts no larger than the most main pairs one scene of that member has
// (claude 3 = 2 + 1, gpt 5 = 5), each part to another judge who saw none of the scene's pairs (main or A/A). Each part is
// matched by as many main pairs of that member from one scene the judge neither saw nor asks again, each scene once per judge
// (whatever the member), and a judge gets no two parts of one scene: in a packet, shown by scene, every scene holds one
// member's pairs, and the asked scenes' (claude, gpt) pair counts are those of the mixed ones. The numbers are drawn. The judges
// are chosen by a search (fewest free judges first, the judge with the most room first). With the judges of the main phase it
// is tried first; when the hiding cannot hold, again with one judge more and then two more (who saw nothing), and that is in
// the key and summary. When none holds, or the packet there already has judgements (judged-*.jsonl), nothing is written or
// removed: it throws why.
function planReask({ run, main, asked, judges, seed }) {
  const J = Array.from({ length: judges }, (_, i) => `J${i + 1}`), mainPairs = Object.entries(main.pairs).filter(([, p]) => p.kind === 'main');
  const seenBy = (sc) => new Set(Object.values(main.pairs).filter((p) => p.scene === sc).flatMap((p) => p.judges));
  const saw = Object.fromEntries(J.map((j) => [j, new Set(Object.values(main.pairs).filter((p) => p.judges.includes(j)).map((p) => p.scene))]));
  const order = (key) => crypto.createHash('sha256').update(seed + key).digest('hex');
  const perScene = {};   // member -> scene -> its main pairs
  for (const [pid, p] of mainPairs) ((perScene[p.member] ??= {})[p.scene] ??= []).push([pid, p]);
  const cap = (m) => Math.max(1, ...Object.values(perScene[m] || {}).map((l) => l.length));
  const units = [];
  for (const { member: m, scene: sc } of asked) {
    const qs = runsOf(run, m, sc, 'new', 'q').filter((q) => runsOf(run, m, sc, 'old', 'q').includes(q));
    const parts = Math.ceil(qs.length / cap(m)) || 0, base = Math.floor(qs.length / Math.max(1, parts)), extra = qs.length - base * parts;
    let at = 0;
    for (let i = 0; i < parts; i++) { const n = base + (i < extra ? 1 : 0); units.push({ m, sc, entry: `${m}|${sc}`, qs: qs.slice(at, at + n), free: J.filter((j) => !seenBy(sc).has(j)) }); at += n; }
  }
  const mine = Object.fromEntries(J.map((j) => [j, []]));
  // the scenes a judge may mix for a member (neither seen nor asked again by it), their pair counts high first, matched to the parts
  // each part of a judge matched to its own scene (any member's parts: distinct scenes) with enough unseen main pairs of its
  // member — by augmenting paths; null when no such matching
  const match = (j) => {
    const asks = new Set(mine[j].map((u) => u.sc)), owner = new Map(), out = new Map();
    const fits = (u) => Object.keys(perScene[u.m] || {}).filter((x) => !saw[j].has(x) && !asks.has(x) && perScene[u.m][x].length >= u.qs.length).sort((x, y) => order(j + u.entry + x).localeCompare(order(j + u.entry + y)));
    const take = (u, seen) => { for (const x of fits(u)) { if (seen.has(x)) continue; seen.add(x); if (!owner.has(x) || take(owner.get(x), seen)) { owner.set(x, u); out.set(u, x); return true; } } return false; };
    for (const u of [...mine[j]].sort((x, y) => y.qs.length - x.qs.length)) if (!take(u, new Set())) return null;
    return out;
  };
  const roomOf = (j) => { const asks = new Set(mine[j].map((u) => u.sc)); return Object.keys(Object.assign({}, ...Object.values(perScene))).filter((x) => !saw[j].has(x) && !asks.has(x)).length - mine[j].length; };
  const todo = [...units].sort((x, y) => x.free.length - y.free.length || order(x.entry).localeCompare(order(y.entry)));
  const bad = todo.find((u) => !u.free.length);
  if (bad) return { why: `every judge saw ${bad.m} ${bad.sc}` };
  let steps = 0;
  const place = (i) => {
    if (i === todo.length) return true;
    if (++steps > 200000) return false;
    const u = todo[i];
    const tries = u.free.filter((j) => !mine[j].some((x) => x.sc === u.sc)).map((j) => { mine[j].push(u); const ok = match(j) ? roomOf(j) : -1; mine[j].pop(); return [j, ok]; })
      .filter(([, r]) => r >= 0).sort((x, y) => y[1] - x[1] || mine[x[0]].length - mine[y[0]].length || x[0].localeCompare(y[0]));
    for (const [j] of tries) { mine[j].push(u); if (place(i + 1)) return true; mine[j].pop(); }
    return false;
  };
  if (!place(0)) return { why: `with ${judges} judges no choice leaves each part of an asked scene its own unseen scene to mix (${[...new Set(todo.map((u) => `${u.m} ${u.sc}`))].join(', ')})` };
  const list = [];
  for (const j of J) {
    const m2s = match(j);
    for (const u of mine[j]) {
      for (const q of u.qs) { const flip = order(`${u.sc}${u.m}${q}`) < order(`x${u.sc}${u.m}${q}`); const a = { form: 'old', run: q }, b = { form: 'new', run: q }; list.push({ kind: 'reask', scene: u.sc, member: u.m, X: flip ? b : a, Y: flip ? a : b, judge: j }); }
      const pool = [...perScene[u.m][m2s.get(u)]].sort(([x], [y]) => order(j + x).localeCompare(order(j + y)));
      for (const [pid, p] of pool.slice(0, u.qs.length)) list.push({ kind: 'mix', scene: p.scene, member: u.m, X: p.X, Y: p.Y, judge: j, from: pid });
    }
  }
  return { list, J, order };
}
export function packReask({ run, read, judges = 4, promptsDir: promptsDirOpt = null }) {
  const main = readJson(path.join(run, 'pack', 'key.json')), out = path.join(run, 'pack-reask');
  const promptsDir = resolvePromptsDir(run, promptsDirOpt || (main.prompts_dir ? path.resolve(run, main.prompts_dir) : null));
  const judged = fs.existsSync(out) ? fs.readdirSync(out).filter((x) => /^judged-/.test(x)) : [];
  if (judged.length) throw new Error(`pack-reask has judgements already (${judged.join(', ')}): not overwritten — move them away first`);
  const seed = main.seed + 'reask';
  const MORE = 2;   // judges added at most (4 -> 6): they are not member calls, the pairs are the same
  let plan = null, note = null;
  const why = [];
  for (let n = judges; n <= judges + MORE && !plan?.list; n++) {
    plan = planReask({ run, main, asked: read.asked, judges: n, seed });
    if (!plan.list) why.push(`${n} judges: ${plan.why}`);
  }
  if (!plan.list) throw new Error(`hidden reask packet not made — ${why.join('; ')}`);
  if (why.length) note = `${why.join('; ')} — ${judges + why.length} judges used`;
  const { list, J, order } = plan;
  const expectedSig = expectedBuildSigOf(run);
  for (const x of list) {
    for (const side of [x.X, x.Y]) {
      const a = answerOf(run, x.member, x.scene, side.form, side.run);
      verifyAnswerSig(a, expectedSig, `${x.member}/${x.scene}-${side.form}-${side.run}.json`);
    }
  }
  const usedScenes = [...new Set(list.map((x) => x.scene))].sort();
  const { infos, crossShape } = collectSceneInfos(promptsDir, usedScenes, main.gab);
  fs.rmSync(out, { recursive: true, force: true });
  fs.mkdirSync(out, { recursive: true });
  const pairs = {}, items = Object.fromEntries(J.map((j) => [j, []]));
  const shuffled = list.map((x, i) => ({ x, k: order(`#${i}${x.scene}${x.kind}${x.from || ''}`) })).sort((a, b) => a.k.localeCompare(b.k)).map((y) => y.x);
  shuffled.forEach((x, i) => { const id = `Q${String(i + 1).padStart(3, '0')}`; pairs[id] = { kind: x.kind, scene: x.scene, member: x.member, X: x.X, Y: x.Y, judges: [x.judge], from: x.from }; items[x.judge].push({ pair: id, scene: x.scene, member: x.member, X: x.X, Y: x.Y }); });
  for (const j of J) if (items[j].length) writePacket(out, j, items[j], run, main.gab, promptsDir, infos);
  const per_judge = Object.fromEntries(J.map((j) => [j, items[j].length]));
  sealKey(path.join(out, 'key.json'), { seed, phase: 'reask', cross_shape: crossShape, prompts_dir: path.relative(run, promptsDir).replace(/\\/g, '/'), gab: main.gab, judges_used: J.length, note, pairs });
  writeJson(path.join(out, 'summary.json'), { judges_used: J.length, note, pairs: list.length, per_judge });
  return { pairs: list.length, per_judge, judges_used: J.length, note };
}
