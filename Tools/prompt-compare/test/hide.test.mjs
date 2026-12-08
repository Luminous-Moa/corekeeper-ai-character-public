// hide.test.mjs — the hidden reask packets at the design's size (design 7-1·7-3: 10 scenes, claude 2 / gpt 8 runs, asked again
// claude 3 / gpt 5): for every number of gpt scenes asked again (1-10, and with claude scenes too) either the packet keeps
// the hiding — the judge saw none of the scene's pairs, a mixed pair comes from a scene the judge never saw nor asks again,
// no pair twice for one judge, as many mixed pairs as asked pairs for each judge, the numbers drawn — or nothing is written
// and the reason is thrown. Answers are made-up files; no CLI.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { packMain, packReask } from '../blind-pack.mjs';
import { readJson } from '../scene.mjs';

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-hide-'));
const SCENES = Array.from({ length: 10 }, (_, i) => `s${String(i + 1).padStart(2, '0')}`);
const PROMPT = (form) => `===== BRIEF =====\n안내 ${form}\n===== TURN =====\n이번 구간 보고(JSON):\n{"trigger":"goal_done","me":{"hp":"10/10"}}\n\n보고 번호 1, 목표 수정 번호 2.\n`;
function makeRun(name, n = SCENES.length) {
  const run = path.join(T, name), scenes = SCENES.slice(0, n);
  for (const sc of scenes) { fs.mkdirSync(path.join(run, 'prompts', sc), { recursive: true }); for (const f of ['old', 'new']) fs.writeFileSync(path.join(run, 'prompts', sc, `${f}.txt`), PROMPT(f)); }
  const answer = (m, sc, form, r) => { const d = path.join(run, 'answers', m); fs.mkdirSync(d, { recursive: true }); fs.writeFileSync(path.join(d, `${sc}-${form}-${r}.json`), JSON.stringify({ member: m, scene: sc, form, run: r, ok: true, parsed: true, answer: { decision: 'keep' }, rounds: [{ ok: true, text: '{}' }] })); };
  for (const sc of scenes) for (const form of ['old', 'new']) { for (let k = 1; k <= 2; k++) answer('claude', sc, form, `r${k}`); for (let k = 1; k <= 8; k++) answer('gpt', sc, form, `r${k}`); }
  packMain({ run, seed: `hide-${name}`, stageOf: Object.fromEntries(scenes.map((sc, i) => [sc, [2, 3, 5][i % 3]])) });
  return { run, answer };
}
function hidingHolds(run) {
  const main = readJson(path.join(run, 'pack', 'key.json')), rk = readJson(path.join(run, 'pack-reask', 'key.json'));
  const mp = Object.values(main.pairs), bad = [];
  const seenBy = (sc) => new Set(mp.filter((p) => p.scene === sc).flatMap((p) => p.judges));
  const saw = (j) => new Set(mp.filter((p) => p.judges.includes(j)).map((p) => p.scene));
  const byJ = {};
  for (const [id, p] of Object.entries(rk.pairs)) (byJ[p.judges[0]] ??= []).push({ id, ...p });
  for (const [j, list] of Object.entries(byJ)) {
    const asked = new Set(list.filter((p) => p.kind === 'reask').map((p) => p.scene));
    for (const p of list) {
      if (p.kind === 'reask' && seenBy(p.scene).has(j)) bad.push(`${p.id} reask ${p.scene}: ${j} saw it`);
      if (p.kind === 'mix' && saw(j).has(p.scene)) bad.push(`${p.id} mix ${p.scene}: ${j} saw it`);
      if (p.kind === 'mix' && asked.has(p.scene)) bad.push(`${p.id} mix ${p.scene}: ${j} asks it again too`);
    }
    const froms = list.filter((p) => p.kind === 'mix').map((p) => p.from);
    if (new Set(froms).size !== froms.length) bad.push(`${j}: a pair twice`);
    const nr = list.filter((p) => p.kind === 'reask').length, nm = froms.length;
    if (nm < nr) bad.push(`${j}: ${nm} mixed for ${nr} asked`);
    // the packet shows the pairs by scene: per member, the asked scenes' pair counts are the mixed scenes' counts
    for (const m of ['claude', 'gpt']) {
      const cnt = (kind) => { const c = {}; for (const p of list.filter((x) => x.member === m && x.kind === kind)) c[p.scene] = (c[p.scene] || 0) + 1; return Object.values(c).sort().join(','); };
      if (cnt('reask') !== cnt('mix')) bad.push(`${j} ${m}: pairs per scene asked [${cnt('reask')}] / mixed [${cnt('mix')}]`);
    }
  }
  // shown by scene with both members' pairs under it: per judge the (claude, gpt) pair counts of the asked scenes are those of the
  // mixed scenes
  for (const [j, list] of Object.entries(byJ)) {
    const tuples = (kind) => { const c = {}; for (const p of list.filter((x) => x.kind === kind)) { c[p.scene] ??= { claude: 0, gpt: 0 }; c[p.scene][p.member]++; } return Object.values(c).map((x) => `${x.claude}/${x.gpt}`).sort().join(' '); };
    if (tuples('reask') !== tuples('mix')) bad.push(`${j}: scenes asked [${tuples('reask')}] / mixed [${tuples('mix')}]`);
  }
  // the numbers are drawn over the whole packet: the asked pairs are not simply the first ones
  const all = Object.keys(rk.pairs).sort(), asked = Object.entries(rk.pairs).filter(([, p]) => p.kind === 'reask').map(([id]) => id).sort();
  if (asked.length >= 3 && JSON.stringify(asked) === JSON.stringify(all.slice(0, asked.length))) bad.push('the asked pairs are the first numbers');
  return bad;
}

const CASES = [...Array.from({ length: 10 }, (_, i) => [`gpt ${i + 1}`, i + 1, 0]), ...[1, 2, 3, 4].map((c) => [`claude ${c}`, 0, c]),
  ['gpt 1 + claude 4', 1, 4], ['gpt 5 + claude 4', 5, 4], ['gpt 6 + claude 3', 6, 3], ['gpt 8 + claude 4', 8, 4], ['gpt 9 + claude 4', 9, 4], ['gpt 10 + claude 4', 10, 4]];
for (const [label, gpt, claude] of CASES) {
  test(`the hidden reask packet at the design's size: ${label} scenes asked again`, () => {
    const { run, answer } = makeRun(label.replace(/\W+/g, '-'));
    const asked = [...SCENES.slice(0, gpt).map((sc) => ({ member: 'gpt', scene: sc })), ...SCENES.slice(10 - claude).map((sc) => ({ member: 'claude', scene: sc }))];
    for (const a of asked) for (const form of ['old', 'new']) for (let k = 1; k <= (a.member === 'gpt' ? 5 : 3); k++) answer(a.member, a.scene, form, `q${k}`);
    let made = null, why = null;
    try { made = packReask({ run, read: { asked } }); } catch (e) { why = String(e.message); }
    assert.ok(made, `the packet holds with 6 judges at most: ${why}`);
    const key = readJson(path.join(run, 'pack-reask', 'key.json'));
    assert.ok(key.judges_used === 4 ? key.note === null : [5, 6].includes(key.judges_used) && new RegExp(`^4 judges: .*${key.judges_used} judges used$`).test(key.note || ''), JSON.stringify({ used: key.judges_used, note: key.note }));
    if (claude) assert.ok(key.judges_used <= 6);
    assert.deepEqual(hidingHolds(run), []);
    assert.equal(made.pairs, asked.reduce((s, a) => s + 2 * (a.member === 'gpt' ? 5 : 3), 0));
  });
}

test('a stopped or refused reask packet leaves the packet that is there, and its judgements, as they are', () => {
  const { run, answer } = makeRun('keep-judged');
  const asked = [{ member: 'gpt', scene: 's01' }];
  for (const form of ['old', 'new']) for (let k = 1; k <= 5; k++) answer('gpt', 's01', form, `q${k}`);
  packReask({ run, read: { asked } });
  const judged = path.join(run, 'pack-reask', 'judged-J1.jsonl');
  fs.writeFileSync(judged, `${JSON.stringify({ pair: 'Q001', q1: '같음', q2: '같음', q3: [] })}\n`);
  assert.throws(() => packReask({ run, read: { asked } }), /judged/);
  assert.ok(fs.existsSync(judged), 'the judgements kept');
  assert.throws(() => packReask({ run, read: { asked: SCENES.map((scene) => ({ member: 'gpt', scene })) }, judges: 1 }), /hidden|judged/);
  // two scenes, both members asked again in both: no number of judges up to 6 can hide it — it stops, after trying 4, 5 and 6
  const two = makeRun('two', 2);
  for (const sc of ['s01', 's02']) for (const form of ['old', 'new']) { for (let k = 1; k <= 5; k++) two.answer('gpt', sc, form, `q${k}`); for (let k = 1; k <= 3; k++) two.answer('claude', sc, form, `q${k}`); }
  assert.throws(() => packReask({ run: two.run, read: { asked: ['s01', 's02'].flatMap((scene) => [{ member: 'gpt', scene }, { member: 'claude', scene }]) } }), /4 judges: .*; 5 judges: .*; 6 judges: /);
  assert.ok(!fs.existsSync(path.join(two.run, 'pack-reask')));
  assert.ok(fs.existsSync(judged) && fs.existsSync(path.join(run, 'pack-reask', 'key.json')), 'nothing removed by a packet that could not be made');
});
