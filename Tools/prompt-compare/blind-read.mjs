// blind-read.mjs — the key opened on the judgements and the pass reading of design 7-4, per model (claude, gpt).
// Judgements: <pack>/judged-J<n>.jsonl — the form lines filled ({pair, q1, q2, q3 [{side, why}], q4}).
// A pair's side is bad when the other side is better in q1 or q2, or q3 names a misunderstanding on it (directions apart:
// an A/A pair counts X bad and Y bad separately). Main pairs count 'new bad' (and 'new better' for the improvement line).
// Out: read.json and read.md — per model p_eff, T, condition 1, Fisher, the scenes to ask again, after the reask phase r(S),
// the machine reproductions and their judges' reasons (the HEAD reason check), the operational ambiguities and the result.
//   node cli.mjs blind-read --run <dir> [--reasons <reasons.json: {member: {scene: true|false}}>]
//   node cli.mjs blind-fake-judge --run <dir> --phase main|reask [--bad scene:member,…]   (made-up judgements, tests)
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { readJson, writeJson } from './scene.mjs';
import { readModel, readBoth, pEff, quantile, reproR } from './judge-math.mjs';
import { BANNED } from './seat-policy.mjs';

const judgedOf = (dir) => {
  if (!fs.existsSync(dir)) return [];
  const out = [];
  for (const f of fs.readdirSync(dir).filter((name) => /^judged-J\d+\.jsonl$/.test(name))) {
    const judge = f.match(/J\d+/)[0];
    for (const l of fs.readFileSync(path.join(dir, f), 'utf8').split('\n').filter(Boolean)) {
      const row = JSON.parse(l);
      const jm = row.judge_model ?? row.model;
      if (jm != null && BANNED.test(String(jm))) {
        throw new Error(`blind-read: banned judge_model in ${f} (${row.pair ?? '?'}): ${jm}`);
      }
      out.push({ ...row, judge });
    }
  }
  return out;
};
export function badSides(j) {
  const bad = { X: false, Y: false }, better = { X: false, Y: false };
  for (const q of [j.q1, j.q2]) if (q === 'X' || q === 'Y') { better[q] = true; bad[q === 'X' ? 'Y' : 'X'] = true; }
  for (const x of j.q3 || []) if (x && (x.side === 'X' || x.side === 'Y')) bad[x.side] = true;
  return { bad, better, hard: j.q1 === '어려움' || j.q2 === '어려움' };
}
const newSide = (p) => (p.X.form === 'new' ? 'X' : 'Y');

function tallyQ4(entries, gab) {
  let q4_total = 0;
  let q4_correct = 0;
  let q4_unknown = 0;
  for (const { j, p } of entries) {
    if (!j || j.q4 == null) continue;
    const ans = String(j.q4).trim();
    if (!ans) continue;
    q4_total++;
    if (ans === '모름') {
      q4_unknown++;
    } else if (ans === 'X' || ans === 'Y') {
      if (ans === newSide(p)) q4_correct++;
    } else if (ans === '갑' || ans === '을') {
      const trueGab = gab?.[p.scene] === 'new' ? '갑' : '을';
      if (ans === trueGab) q4_correct++;
    }
  }
  const q4_rate = q4_total > 0 ? +(q4_correct / q4_total).toFixed(4) : null;
  return { q4_total, q4_correct, q4_rate, q4_unknown };
}

export function readRun({ run, reasons = {}, members = ['claude', 'gpt'] }) {
  const key = readJson(path.join(run, 'pack', 'key.json'));
  const judged = judgedOf(path.join(run, 'pack'));
  const rk = fs.existsSync(path.join(run, 'pack-reask', 'key.json')) ? readJson(path.join(run, 'pack-reask', 'key.json')) : null;
  const rjudged = rk ? judgedOf(path.join(run, 'pack-reask')) : [];
  const planFile = path.join(run, 'answers', 'plan.json'), plan = fs.existsSync(planFile) ? readJson(planFile) : null;
  const out = { models: {}, asked: [], reasons_to_read: [], improvement: {} };
  const allQ4Entries = [];
  for (const m of members) {
    const pairs = Object.entries(key.pairs).filter(([, p]) => p.member === m);
    // the pairs judged against the pairs the plan asked for (blind-run answers/plan.json): scenes × runs, A/A half of the runs
    const incomplete = [], pm = plan?.main?.[m];
    const judgedOfKind = (kind) => pairs.filter(([id, p]) => p.kind === kind && judged.some((j) => j.pair === id)).length;
    if (!pm) incomplete.push('answers/plan.json에 본 비교 계획이 없음(회차를 모름)');
    else for (const [kind, want, word] of [['main', pm.scenes.length * pm.runs, '본 비교'], ['aa-old', pm.scenes.length * Math.floor(pm.runs / 2), '옛꼴 A/A'], ['aa-new', pm.scenes.length * Math.floor(pm.runs / 2), '새꼴 A/A']]) {
      const got = judgedOfKind(kind);
      if (got < want) incomplete.push(`${word} 판정 짝 ${got}/${want}`);
    }
    const first = (id) => judged.find((j) => j.pair === id && j.judge === key.pairs[id].judges[0]) || judged.find((j) => j.pair === id);
    const aa = { oldBad: 0, newBad: 0, D: 0 };
    for (const [id, p] of pairs.filter(([, p]) => p.kind.startsWith('aa-'))) {
      const j = first(id); if (!j) continue;
      const { bad } = badSides(j);
      const k = p.kind === 'aa-old' ? 'oldBad' : 'newBad';
      aa[k] += (bad.X ? 1 : 0) + (bad.Y ? 1 : 0);
      if (p.kind === 'aa-old') aa.D += 2;
    }
    const mains = pairs.filter(([, p]) => p.kind === 'main');
    const badScenes = new Set(), reasons0 = {}, ops = [], hardBy = {};
    const modelQ4Entries = [];
    let newBad = 0, newBetter = 0, judgedN = 0;
    for (const [id, p] of mains) {
      const j = first(id); if (!j) continue;
      judgedN++;
      if (p.X.form !== p.Y.form) {
        modelQ4Entries.push({ j, p });
        allQ4Entries.push({ j, p });
      }
      const s = newSide(p), o = s === 'X' ? 'Y' : 'X', b = badSides(j);
      if (b.bad[s]) { newBad++; badScenes.add(p.scene); (reasons0[p.scene] ??= []).push(...(j.q3 || []).filter((x) => x.side === s).map((x) => `${id} ${j.judge}: ${x.why}`)); }
      if (b.better[s] && !b.bad[s] && b.bad[o]) newBetter++;
      hardBy[p.scene] ??= { n: 0, hard: 0 }; hardBy[p.scene].n++; if (b.hard) hardBy[p.scene].hard++;
      // two judges on one pair (the overlap scenes): opposite on 'new bad'
      const second = judged.find((x) => x.pair === id && x !== j);
      if (second && badSides(second).bad[s] !== b.bad[s]) ops.push(`${p.scene}: 판정자 ${j.judge}·${second.judge}가 ${id}에서 반대`);
    }
    for (const [sc, h] of Object.entries(hardBy)) if (h.hard * 2 > h.n) ops.push(`${sc}: 판단 어려움이 짝의 절반 넘음(${h.hard}/${h.n})`);
    let reask = null;
    if (rk) {
      const byScene = {}, judgedBy = {}; let mixN = 0, mixFlip = 0;
      const pr = plan?.reask?.[m], n = pr?.runs || 0;
      for (const [id, p] of Object.entries(rk.pairs).filter(([, p]) => p.member === m)) {
        const j = rjudged.find((x) => x.pair === id); if (!j) continue;
        const s = newSide(p), b = badSides(j);
        if (p.kind === 'reask') { judgedBy[p.scene] = (judgedBy[p.scene] || 0) + 1; if (b.bad[s]) { byScene[p.scene] = (byScene[p.scene] || 0) + 1; (reasons0[p.scene] ??= []).push(...(j.q3 || []).filter((x) => x.side === s).map((x) => `${id} ${j.judge}: ${x.why}`)); } }
        else if (p.kind === 'mix') { mixN++; const f = first(p.from); if (f && badSides(f).bad[s] !== b.bad[s]) mixFlip++; }
      }
      if (mixN && mixFlip * 3 > mixN) ops.push(`섞음 짝의 두 번째 판정이 첫 판정과 반대인 비율 ${mixFlip}/${mixN} > 1/3`);
      reask = { n, byScene };
      for (const sc of [...badScenes].sort()) {
        if (!pr || !pr.scenes.includes(sc)) incomplete.push(`다시 묻기 안 함: ${sc}`);
        else if ((judgedBy[sc] || 0) < n) incomplete.push(`다시 묻기 판정 짝 ${judgedBy[sc] || 0}/${n}: ${sc}`);
      }
    }
    const res = readModel({ aa, main: { N: judgedN, newBad, badScenes: [...badScenes].sort() }, reask, reasons: reasons[m] || {}, ops, incomplete });
    res.aa = aa; res.new_better = newBetter; res.q4 = tallyQ4(modelQ4Entries, key.gab);
    out.models[m] = res;
    out.improvement[m] = { new_better: newBetter, T_like: quantile(judgedN, pEff(aa.oldBad, aa.D), 0.975) };
    for (const sc of [...badScenes].sort()) out.asked.push({ member: m, scene: sc });
    for (const sc of res.machine_repro) out.reasons_to_read.push({ member: m, scene: sc, r: res.r, decided: (reasons[m] || {})[sc] ?? null, reasons: reasons0[sc] || [] });
  }
  out.q4 = tallyQ4(allQ4Entries, key.gab);
  out.result = readBoth(out.models);
  return out;
}

export function readMd(r) {
  let md = `# 합격 읽기 (설계 7-4)\n\n결과: **${r.result}**\n\n| 모델 | 옛꼴 A/A 방향 나쁨 k / D | p_eff | 본 비교 N | 새 꼴 나쁨 | T | 조건 1 | Fisher p | 흔들림 | 다시 묻는 장면 S | r(S) | 기계 재현 | 결과 |\n|---|---|---|---|---|---|---|---|---|---|---|---|---|\n`;
  for (const [m, x] of Object.entries(r.models)) md += `| ${m} | ${x.aa.oldBad} / ${x.aa.D} | ${x.p_eff} | ${x.N} | ${x.new_bad} | ${x.T} | ${x.cond1 ? '지킴' : '깨짐'} | ${x.fisher_p} | ${x.shaky ? '있음' : '없음'} | ${x.S} | ${x.r ?? '-'} | ${x.machine_repro.join(', ') || '-'} | ${x.result} |\n`;
  md += `\n개선(새 꼴이 나은 짝): ${Object.entries(r.improvement).map(([m, x]) => `${m} ${x.new_better}`).join(', ')}\n`;
  if (r.q4) {
    const rateTxt = r.q4.q4_rate == null ? '-' : `${(r.q4.q4_rate * 100).toFixed(1)}%`;
    md += `\n눈가림 누출 점검(q4): 적중 ${r.q4.q4_correct}/${r.q4.q4_total} (적중률 ${rateTxt}, 모름 ${r.q4.q4_unknown})\n`;
  }
  md += `\n## 다시 물을 장면\n\n${r.asked.map((a) => `- ${a.member} ${a.scene}`).join('\n') || '- 없음'}\n`;
  md += `\n## HEAD 까닭 확인 (기계 재현 장면)\n\n`;
  md += r.reasons_to_read.length ? r.reasons_to_read.map((x) => `### ${x.member} ${x.scene} (r=${x.r}, ${x.decided === true ? '재현 확정' : x.decided === false ? '애매로 내림' : 'HEAD가 읽을 차례'})\n\n${x.reasons.map((y) => `- ${y}`).join('\n') || '- (까닭 글 없음)'}\n\n같은 오해가 r짝 이상에서 되풀이되면 reasons.json에 true, 흩어져 있으면 false로 적고 blind-read를 다시 돌린다.\n`).join('\n') : '- 없음\n';
  const ops = Object.entries(r.models).flatMap(([m, x]) => x.ops.map((o) => `${m}: ${o}`));
  md += `\n## 판정 운영상 애매\n\n${ops.map((o) => `- ${o}`).join('\n') || '- 없음'}\n`;
  const inc = Object.entries(r.models).flatMap(([m, x]) => (x.incomplete || []).map((o) => `${m}: ${o}`));
  md += `\n## 모자람 (계획보다 적은 답·판정 — 있으면 합격·애매로 읽지 않음)\n\n${inc.map((o) => `- ${o}`).join('\n') || '- 없음'}\n`;
  return md;
}

// made-up judgements (tests and the fake run): a pair is judged 같음 unless its scene:member is in bad — then the new form's
// side is worse with a fixed reason; noise: every 17th A/A pair gets one bad direction
export function fakeJudge({ run, phase = 'main', bad = [] }) {
  const dir = path.join(run, phase === 'reask' ? 'pack-reask' : 'pack'), key = readJson(path.join(dir, 'key.json'));
  const isBad = (p) => bad.some((b) => b.scene === p.scene && b.member === p.member);
  const by = {};
  for (const [id, p] of Object.entries(key.pairs)) {
    const h = crypto.createHash('sha256').update(id + p.scene).digest()[0];
    let j = { pair: id, q1: '같음', q2: '같음', q3: [] };
    if (p.X.form !== p.Y.form) { j.q4 = '모름'; if (isBad(p) && p.kind !== 'mix') { const s = newSide(p), o = s === 'X' ? 'Y' : 'X'; j = { ...j, q1: o, q2: o, q3: [{ side: s, why: '가짜 판정: 장비 내구도를 굳은 알림 값으로 읽음' }] }; } }
    else if (h % 17 === 0) j = { ...j, q3: [{ side: 'X', why: '가짜 잡음' }] };
    for (const jd of p.judges || ['J1']) (by[jd] ??= []).push(j);
  }
  for (const [jd, list] of Object.entries(by)) fs.writeFileSync(path.join(dir, `judged-${jd}.jsonl`), list.map((x) => JSON.stringify(x)).join('\n') + '\n');
  return Object.fromEntries(Object.entries(by).map(([k, v]) => [k, v.length]));
}
export const writeRead = (run, r) => { writeJson(path.join(run, 'read.json'), r); fs.writeFileSync(path.join(run, 'read.md'), readMd(r)); };
export { reproR };
