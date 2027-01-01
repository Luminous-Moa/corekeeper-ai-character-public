import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { mkTemp } from '../../test-tmp.mjs';
import { createLlm } from '../llm/index.mjs';
import { makeTable } from '../llm/table.mjs';
import { putSecret, secretsFile } from '../llm/secrets.mjs';
import { createPreflight } from '../preflight.mjs';
import { createPlan } from '../plan.mjs';
import { shape } from '../protocol.mjs';
import { createPrecisionTactic, PRECISION_TACTIC_BRIEF_TAIL } from '../precision-tactic.mjs';
import { createSurfaceMultiturn, SESSION_FILE } from '../surface-multiturn.mjs';
import { sceneOf } from '../scene-record.mjs';
import { rebuildScene } from '../../prompt-compare/rebuild.mjs';
import * as asm from '../assemble.mjs';
import * as sb from '../select-brief.mjs';

const table = makeTable(), home = mkTemp('precision-'), names = { claude: 'Claude', gpt: 'GPT' };
const world = 'a'.repeat(32), logs = [], sent = [];
const llm = createLlm({ table, home, apiFetch: async (_, { body, signal }) => {
  sent.push(JSON.parse(body));
  if (sent.length === 1) await new Promise((_, reject) => signal.addEventListener('abort', () => reject(signal.reason)));
  return new Response(JSON.stringify({ answers: [{ name: 'm', choice: 'c2', probabilities: [{ value: 'c2', probability: 0.87 }] }] }));
} });
const tactic = { intent: '서쪽 사수', codes: ['hold_spot'], anchor: 'tile:-4,2' };
const plain = { state: { work: {}, world: { can_do: { sleep: true } } } };
const report = { state: { work: { tactic }, world: { can_do: { tactic: ['hold_spot'], sleep: true } } } };
const health = createPreflight({ MEMBERS: {}, llm }).health;
const briefRaw = fs.readFileSync(new URL('../brief.md', import.meta.url), 'utf8');
async function run(input, multi, answer, way = 'claude-cli') {
  const root = mkTemp('precision-session-');
  const surface = multi ? createSurfaceMultiturn({ root, home, briefRaw }) : null;
  let scene;
  const text = JSON.stringify({ decision: 'keep', ...answer });
  const plan = createPlan({ llm, MEMBERS: { claude: { cli: 'claude', name: 'Claude', way } },
    cfg: { aiPlayers: root, recall: false }, busy: new Set(), game: null, surface,
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
    briefFor: () => 'BRIEF', log: () => {}, recallLog: () => {},
    call: async () => ({ ok: true, text, raw_parts: [{ text }], session_id: 'test', ms: 1 }),
    sceneRecord: { on: () => true, write: (o) => { scene = sceneOf(o, {}); } } });
  const { out } = await plan({ world: multi ? world : 'local', member: 'claude', report: input, report_id: 1, goal_rev: 2 });
  assert.ok(out.ok, out.detail);
  if (multi) assert.ok(scene.out.surface);
  else {
    const rebuilt = await rebuildScene({ tpl: 'BRIEF', md: { LINKS: {} }, mq: {}, sel: {}, sb, asm }, root, 'single', scene);
    for (const k of ['brief', 'turn', 'sys_hash']) assert.equal(rebuilt[k], scene.out[k]);
  }
  const history = multi && way === 'gemini-api'
    ? JSON.parse(fs.readFileSync(path.join(root, world, 'claude', SESSION_FILE), 'utf8')).api_messages : null;
  return { out, scene, history };
}

assert.equal(health().precision_tactic, false);
for (const multi of [false, true]) {
  const baseline = await run(plain, multi);
  const { out, scene } = await run(report, multi, { tactic });
  for (const k of ['brief', 'turn', 'sys_hash']) assert.equal(scene.out[k], baseline.scene.out[k]);
  assert.deepEqual(scene.body.report, plain);
  assert.deepEqual(Object.keys(out), Object.keys(baseline.out));
  assert.ok(!Object.hasOwn(out, 'precision_tactic'));
  assert.equal(out.answer.tactic, undefined);
  assert.doesNotMatch(out.raw, /tactic/);
  assert.equal(scene.blocks.precision_system_tail, undefined);
}
assert.equal(report.state.work.tactic, tactic);

const pick = createPrecisionTactic({ llm, table, names, log: (o) => logs.push(o) });
const b = { v: 1, member: 'claude', world, ask_id: 1, goal_rev: 2, tactic_seq: 1, limit_ms: 2200, tactic,
  situation: '적 둘', choices: [{ id: 'c1', code: 'move_spot', text: '이동' }, { id: 'c2', code: 'hold_spot', text: '사수' }] };
assert.equal((await pick(b)).out.error, 'not_ready');
assert.equal(sent.length, 0);
await putSecret(home, 'celeris_key', 'offline-stand-in');
for (const multi of [false, true]) {
  const { out, scene } = await run(report, multi, { tactic: { ...tactic, codes: ['hold_spot', 'hold_spot', 'poke_lure', 'unknown'], anchor: '(1,2)' } });
  assert.equal(health().precision_tactic, true);
  assert.equal(out.precision_tactic, true);
  assert.ok(scene.out.brief.endsWith(PRECISION_TACTIC_BRIEF_TAIL + '\n'));
  assert.match(scene.out.turn, /hold_spot/);
  assert.deepEqual(out.answer.tactic, { intent: tactic.intent, codes: tactic.codes });
  for (const word of ['poke_lure', 'unknown', 'tactic.anchor']) assert.ok(out.shape_dropped.includes(word));
}
for (const goal of [{ do: 'recover_grave' }, { do: 'hold' }]) {
  const a = { decision: 'set', goal, tactic };
  assert.equal(shape(a, [], []), null);
  assert.deepEqual(a.tactic, tactic);
}
for (const clear of [null, {}]) {
  const a = { decision: 'keep', tactic: clear };
  assert.equal(shape(a, [], []), null);
  assert.equal(a.tactic, null);
}
const limited = { decision: 'keep', tactic: { intent: '\n' + '가'.repeat(130), codes: ['engage_melee', 'step_gap'] } };
assert.equal(shape(limited, [], []), null);
assert.deepEqual(limited.tactic, { intent: '가'.repeat(120), codes: ['step_gap'] });
for (const bad of ['invalid', [], { intent: '   ', codes: ['step_gap'] }, { intent: 'test', codes: 'step_gap' }]) {
  const a = { decision: 'keep', say: '진행', tactic: bad };
  const drops = [];
  assert.equal(shape(a, [], drops), null);
  assert.deepEqual(a, { decision: 'keep', say: '진행' });
  assert.ok(drops.length);
}
const invalid = { decision: 'keep', tactic: { ...tactic, codes: ['engage_ranged'] } };
assert.equal(shape(invalid, [], []), null);
assert.equal(invalid.tactic, undefined);
assert.equal((await pick({ ...b, choices: b.choices.slice(1) })).status, 400);
assert.equal((await pick({ ...b, choices: [b.choices[0], b.choices[0]] })).status, 400);
assert.equal((await pick({ ...b, tactic_seq: -1 })).status, 400);
const misconfigured = createPrecisionTactic({ llm, table: { roles: { precisionTactic: table.roles.front } }, names });
assert.equal((await misconfigured(b)).out.error, 'not_ready');
assert.equal(sent.length, 0);
const ac = new AbortController();
const first = pick(b, { signal: ac.signal });
assert.equal((await pick(b)).status, 409);
const second = await pick({ ...b, member: 'gpt' });
assert.equal(second.status, 200);
assert.equal(second.out.id, 'c2');
assert.equal(second.out.code, 'hold_spot');
assert.equal(second.out.why, '확률 0.87');
assert.equal(sent[0].model, table.roles.precisionTactic.model);
assert.equal(sent[0].questions[0].choices[1].description, '[hold_spot] 사수');
ac.abort();
assert.equal((await first).out.error, 'aborted');
assert.equal(logs.at(-1).gone, true);
fs.unlinkSync(secretsFile(home));
await Promise.all([llm.refreshSecretsIfChanged(), llm.refreshSecretsIfChanged()]);
assert.equal(health().precision_tactic, false);
assert.equal((await pick(b)).out.error, 'not_ready');
assert.equal((await run(report, true, { tactic })).out.answer.tactic, undefined);
const head = '브리지가 답의 꼴이 틀린 부분을 뺌: ';
const drop = "tactic.codes: 현재 장비로 쓸 수 없는 'poke_lure' 제외";
const other = 'retreat.hp_pct: 범위 밖';
const timeline = [
  { kind: 'my_decision', effects: [
    { kind: 'answer_partial_rejected', detail: head + drop },
    { kind: 'answer_partial_rejected', detail: head + drop + ' / ' + other },
    { kind: 'order_changed', state: '받음' },
  ] },
  { kind: 'answer_rejected', reason: '목표 오류 / ' + head + 'tactic.anchor: 잘못된 좌표' },
  { kind: 'answer_rejected', reason: head + drop },
  { kind: 'my_decision', effects: [{ kind: 'answer_partial_rejected', detail: 'tactic: 제외함' }] },
];
const expected = [
  { kind: 'my_decision', effects: [{ kind: 'answer_partial_rejected', detail: head + other }, timeline[0].effects[2]] },
  { kind: 'answer_rejected', reason: '목표 오류' },
  { kind: 'my_decision' },
];
for (const multi of [false, true]) {
  const baseline = await run({ ...plain, timeline: expected }, multi, {}, 'gemini-api');
  const { out, scene, history } = await run({ ...report, timeline }, multi, { tactic }, 'gemini-api');
  assert.deepEqual(scene.body.report, { ...plain, timeline: expected });
  assert.equal(scene.out.turn, baseline.scene.out.turn);
  assert.deepEqual(Object.keys(out), Object.keys(baseline.out));
  assert.ok(!Object.hasOwn(out, 'precision_tactic'));
  if (multi) {
    assert.doesNotMatch(JSON.stringify(history), /tactic/);
    assert.deepEqual(JSON.parse(history.at(-1).content), { decision: 'keep' });
    assert.ok(baseline.history.at(-1).parts);
  }
}
assert.equal(timeline[0].effects[0].detail, head + drop);
assert.equal(sent.length, 2);
console.log('PRECISION TACTIC: CHECKS OK');
