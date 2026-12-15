// 제련 겹침 커밋 B (2026-11-15 제련겹침계획 design.md 5-1 #20~#23, 6장): the bridge side of the smelt overlap call — pure functions only
// (no CLI, no game). The recall loop's first-call limit is tested in recall-loop.test.mjs.
// Run: node test/smelt-overlap.test.mjs
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { STATES, situationsOf, loadTable } from '../select-retrieve.mjs';
import { readWorldFacts } from '../worldfacts.mjs';
import { splitBrief } from '../select-brief.mjs';
import { worldFrom } from './world-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

const OVERLAP = "계획 4/5단계 'smelt take CopperBar'(station:Furnace@-3,0)에서 약 100초 서서 기다리게 될 것 같음";
const DEFERRED = 'station:Furnace@-3,0 CopperBar 꺼내기 미룸 — 내 몫 약 20개, 지금 돌아가면 약 40초 섬';

console.log('state functions: by body.world_facts flags, not the trigger');
const wfOv = worldFrom({ timeline: [{ kind: 'smelt_overlap', ago_s: 1, text: OVERLAP }] }), wfDf = worldFrom({ state: { world: { smelt_deferred: DEFERRED } } }), wfEmpty = worldFrom({});
const pOv = readWorldFacts(wfOv), pDf = readWorldFacts(wfDf), pEmpty = readWorldFacts(wfEmpty);
ok(STATES.smelt_overlap({}, null, null, pOv) && !STATES.smelt_overlap({}, null, null, pEmpty) && !STATES.smelt_overlap({ timeline: [{ kind: 'smelt_overlap', ago_s: 1, text: OVERLAP }] }, null, null, null), 'smelt_overlap: true only when world_facts.smelt.has_overlap is true');
ok(STATES.smelt_deferred({}, null, null, pDf) && !STATES.smelt_deferred({ wake: { trigger: 'smelt_overlap' } }, null, null, pEmpty), 'smelt_deferred: true only when world_facts.smelt.has_deferred is true');

console.log('situations (select-bridge.json): both → smelt, also when merged into another trigger');
const table = loadTable();
for (const [trigger, field] of [['smelt_overlap', 'smelt_overlap'], ['retry', 'smelt_overlap'], ['plan_done', 'smelt_deferred'], ['periodic', 'smelt_deferred']]) {
  const r = {
    wake: { trigger },
    timeline: field === 'smelt_overlap' ? [{ kind: 'smelt_overlap', ago_s: 1, text: OVERLAP }] : [],
    state: { work: { goal_now: { text: '없음', by: 'none' } }, body: {}, world: field === 'smelt_deferred' ? { smelt_deferred: DEFERRED } : {} },
    recent: {},
  };
  const s = situationsOf(r, table, [], null, null, worldFrom(r));
  ok(s.situations.includes(field) && s.goals.has('smelt'), `trigger ${trigger} with ${field}: the situation and the smelt section`, JSON.stringify(s.situations));
}
const none = situationsOf({ wake: { trigger: 'smelt_overlap' }, timeline: [], state: { work: {}, body: {}, world: {} }, recent: {} }, table, [], null, null, wfEmpty);
ok(!none.situations.includes('smelt_overlap') && !none.situations.includes('smelt_deferred'), 'the trigger without the flag is not the situation');
const raw = JSON.parse(fs.readFileSync(path.join(HERE, '..', 'select-bridge.json'), 'utf8'));
ok(raw.situations.smelt_overlap?.when?.state === 'smelt_overlap' && raw.situations.smelt_deferred?.when?.state === 'smelt_deferred' && !raw.situations.smelt_overlap.when.trigger,
  'both situations are tied to a state (a trigger would miss a smelt_overlap merged into another one)');

console.log('no memory search for a smelt_overlap report (plan.mjs)');
const plan = fs.readFileSync(path.join(HERE, '..', 'plan.mjs'), 'utf8');
ok(plan.includes("const overlap = trig === 'smelt_overlap';") && plan.includes('const noSearch = !cfg.recall || !ctx || capRetry || overlap;') && plan.includes("'제련 겹침 판단은 보고의 timeline(smelt_overlap) 사실로 한다'"),
  'trigger smelt_overlap → noSearch, with its own words (a merged one keeps its trigger\'s rule)');

console.log('the brief (brief.md, brief-sections.json)');
const S = splitBrief(fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8'));
const ov = S.chunks.find((c) => c.id === 'b.f.smelt_overlap'), df = S.chunks.find((c) => c.id === 'b.f.smelt_deferred');
ok(S.ok && S.notes.length === 0, `the brief splits as its table says (${S.why || ''}${S.notes.join('; ')})`);
ok(ov && ov.kind === 'field' && ov.follows.includes('timeline:smelt_overlap') && ov.text.startsWith('- timeline(smelt_overlap):') && df && df.kind === 'field' && df.follows.includes('state.world.smelt_deferred') && df.text.startsWith('- state.world.smelt_deferred(있을 때):'),
  'the two field lines are carried only when the report has the field');
const wake = S.chunks.find((c) => c.id === 'b.f.wake'), rplan = S.chunks.find((c) => c.id === 'b.r.plan');
ok(wake.text.includes('smelt_overlap 같은 시설에 여러 계획의 넣기가 겹쳐') && rplan.text.includes('그 어림(timeline smelt_overlap)이 오면'), 'the trigger list and the plan rule name it');
ok(!S.always.includes('- timeline(smelt_overlap):') && !S.always.includes('- state.world.smelt_deferred(있을 때):'), 'the fixed part (the prompt cache) does not carry the two field lines');

console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
