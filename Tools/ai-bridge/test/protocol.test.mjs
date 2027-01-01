// The bridge's reply contract (protocol.mjs) and the decision's early returns (plan.mjs, preflight.mjs) without a CLI,
// a game or a server: shape() and cliErr() tables, the 200 envelope's keys in order, every error envelope's status, keys
// and values, plan() with a mocked preflight and a fake chat (statuses, the limit log line, the plan.jsonl line's keys in
// order), preflight with a mocked LLM layer. The expected lists are copied from bridge.mjs at 3c3adbe/rf-S0 (:206-300,
// :324-326): a change here is a change of the contract with the mod (AIPlanner.cs).
// When test/fixtures/plan/ exists (refactor S1, owned by the C# worker), each fixture envelope is checked against the
// same key lists (PLAN_FIXTURES=<dir> points elsewhere, e.g. the ai-refactor worktree); otherwise that part says skipped.
// Run: node test/protocol.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { createItemNames } from '../item-names.mjs';
import { aboutKey, aboutKeys, shape, dropsText, cliErr, envelope, errUnknownMember, errBusy, errSpawn, errLogin, errAuth, errNotFound, errBridge, PLAN_PREF_TEXT_MAX } from '../protocol.mjs';
import { createPlan } from '../plan.mjs';
import { createPreflight } from '../preflight.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
const keys = (o) => Object.keys(o);

// ---- the contract, as bridge.mjs had it (rf-S0)
const ENVELOPE_KEYS = ['ok', 'member', 'cli', 'model', 'effort', 'ms', 'report_id', 'goal_rev', 'answer', 'raw', 'error', 'detail',
  'prompt_chars', 'turn_chars', 'answer_chars', 'usage', 'usage_last', 'stderr_api_override', 'calls', 'searches', 'prefetch_used', 'recall_summary'];
// 기억 SQLite B10: memdb_note (only when the read switch on changed a member's state) goes just before recall_summary
const ENVELOPE_KEYS_NOTE = [...ENVELOPE_KEYS.slice(0, -1), 'memdb_note', 'recall_summary'];
const PLAN_LOG_KEYS = ['member', 'cli', 'model', 'ms', 'ok', 'error', 'world', 'report_id', 'goal_rev', 'trigger', 'turn_chars', 'prompt_chars', 'answer_chars', 'sys_chars', 'sys_hash', 'usage',
  'rounds', 'recall', 'calls', 'prefetch_used', 'select', 'total_ms', 'recall_end', 'no_search', 'mem_note', 'answer', 'prefetch'];   // mem_note/prefetch only when set
const ERRORS = {   // name -> [status, body] for given inputs
  unknownMember: [errUnknownMember({ claude: {}, gpt: {}, gemini: {}, grok: {} }), 400, { ok: false, error: 'unknown member', detail: 'members: claude, gpt, gemini, grok' }],
  busy: [errBusy(), 409, { ok: false, error: 'busy' }],
  spawn: [errSpawn('codex'), 503, { ok: false, error: 'spawn', detail: 'codex CLI not found' }],
  login: [errLogin({ authNote: 'not logged in (LoginGate)' }), 503, { ok: false, error: 'login', detail: 'not logged in (LoginGate)' }],
  auth: [errAuth('claude', { authMethod: 'apiKey' }), 503, { ok: false, error: 'auth', detail: 'claude: authMethod=apiKey (refusing: not the subscription)' }],
  notFound: [errNotFound(), 404, { ok: false, error: 'not found' }],
  bridge: [errBridge(new SyntaxError('Unexpected token x' + 'y'.repeat(400))), 500, { ok: false, error: 'bridge', detail: ('Unexpected token x' + 'y'.repeat(400)).slice(0, 300) }],
};

console.log('shape()');
const SHAPE = [
  [null, 'no-json'], ['text', 'no-json'], [{}, 'bad decision'], [{ decision: 'recall' }, 'bad decision'],
  [{ decision: 'hold' }, null], [{ decision: 'ask', say: '어디로 갈까요?' }, null], [{ decision: 'hold', say: 3 }, 'bad say'], [{ decision: 'hold', say: null }, null],
  // 자연어 명령: keep, and the optional order about the host instruction
  [{ decision: 'keep' }, null], [{ decision: 'keep', say: '계속 캘게', order: 'follow' }, null], [{ decision: 'hold', order: 'defer' }, null], [{ decision: 'set', goal: { do: 'explore' }, order: 'drop' }, null], [{ decision: 'keep', order: 'done' }, null], [{ decision: 'keep', order: 'later' }, null], [{ decision: 'keep', problem: '버섯 야수에게 세 번 짐' }, null], [{ decision: 'keep', problem: 3 }, 'bad problem'],
  // 검수 작은 지적 2: an order outside the four is dropped (no re-ask); 합의 3e: a plan of goal steps
  [{ decision: 'set', plan: [{ do: 'gather', item: 'Wood', count: 15 }, { do: 'craft', item: 'WoodHelm', count: 1 }, { do: 'home' }] }, null],
  [{ decision: 'set', plan: [] }, 'plan must be a nonempty list of goals'], [{ decision: 'set', plan: 'gather' }, 'plan must be a nonempty list of goals'],
  [{ decision: 'set', plan: Array(11).fill({ do: 'explore' }) }, null],
  [{ decision: 'set', plan: [{ do: 'explore' }, { do: 'gather', item: 'Wood' }] }, 'plan[1]: gather needs item and integer count'],
  [{ decision: 'set', plan: [{ do: 'build' }] }, 'plan[0]: bad goal.do'],
  [{ decision: 'set' }, 'bad goal.do'], [{ decision: 'set', goal: { do: 'build' } }, 'bad goal.do'],
  ...['explore', 'follow', 'home', 'farm', 'cook'].map((d) => [{ decision: 'set', goal: { do: d } }, null]),
  [{ decision: 'set', goal: { do: 'store' } }, null], [{ decision: 'set', goal: { do: 'store', item: 'Wood' } }, null], [{ decision: 'set', goal: { do: 'store', item: 5 } }, 'store item must be a string'],
  [{ decision: 'set', goal: { do: 'gather', item: 'Wood', count: 5 } }, null], [{ decision: 'set', goal: { do: 'gather', item: 'Wood' } }, 'gather needs item and integer count'],
  [{ decision: 'set', goal: { do: 'gather', item: 'Wood', count: 2.5 } }, 'gather needs item and integer count'], [{ decision: 'set', goal: { do: 'gather', item: 'Wood', count: '5' } }, 'gather needs item and integer count'],
  [{ decision: 'set', goal: { do: 'craft', count: 1 } }, 'craft needs item and integer count'], [{ decision: 'set', goal: { do: 'craft', item: 'CopperBar', count: 1 } }, null],
  [{ decision: 'set', goal: { do: 'gather', item: 'Wood', count: 3.0 } }, null],
  // 제작대-놓기: goto needs a where; place an item, where / count optional
  [{ decision: 'set', goal: { do: 'goto', where: 'ore:CopperOre@-40,12' } }, null], [{ decision: 'set', goal: { do: 'goto' } }, 'goto needs where (a place)'],
  [{ decision: 'set', goal: { do: 'place', item: 'CopperAnvil' } }, null], [{ decision: 'set', goal: { do: 'place', item: 'CopperAnvil', where: 'base' } }, null],
  [{ decision: 'set', goal: { do: 'place', item: 'WoodBridge', where: 'line:3,4,7,4', count: 5 } }, null], [{ decision: 'set', goal: { do: 'place', where: 'base' } }, 'place needs item (where a string, count an integer when given)'],
  [{ decision: 'set', goal: { do: 'place', item: 'Torch', where: 3 } }, 'place needs item (where a string, count an integer when given)'],
  [{ decision: 'set', plan: [{ do: 'place', item: 'CopperAnvil', where: 'base' }, { do: 'craft', item: 'CopperSword', count: 1 }] }, null],
  // pickup: where tile:x,y (int32) required, shared where-only keys
  [{ decision: 'set', goal: { do: 'pickup', where: 'tile:4,5' } }, null],
  [{ decision: 'set', goal: { do: 'pickup', where: ' tile:-3,12 ' } }, null],
  [{ decision: 'set', goal: { do: 'pickup', where: 'tile:4,5', count_is: 'total' } }, null],
  [{ decision: 'set', goal: { do: 'pickup' } }, 'pickup needs where: tile:x,y'],
  [{ decision: 'set', goal: { do: 'pickup', where: '' } }, 'pickup needs where: tile:x,y'],
  [{ decision: 'set', goal: { do: 'pickup', where: 'base' } }, 'pickup where must be tile:x,y'],
  [{ decision: 'set', goal: { do: 'pickup', where: 'chest:4,5' } }, 'pickup where must be tile:x,y'],
  [{ decision: 'set', goal: { do: 'pickup', where: 'tile:2147483648,0' } }, 'pickup where must be tile:x,y'],
  [{ decision: 'set', goal: { do: 'pickup', where: 'tile:4,5', item: 'Wood' } }, 'pickup takes where only'],
  [{ decision: 'set', goal: { do: 'pickup', where: 'tile:4,5', count: 1 } }, 'pickup takes where only'],
  [{ decision: 'set', goal: { do: 'pickup', where: 'tile:4,5', note: 'x' } }, 'pickup takes where only'],
  // clear_floor: unique bridge normalization & boundary cases (shared cases live in goal-contract.json)
  [{ decision: 'set', goal: { do: 'clear_floor', where: ' rect:0,0,4,3 ', item: ' GroundSlime ' } }, null],
  [{ decision: 'set', goal: { do: 'clear_floor', where: 'line:1,2,1,8', item: null, count: null } }, null],
  [{ decision: 'set', goal: { do: 'clear_floor', where: '' } }, 'clear_floor needs where: tile:x,y, rect:x1,y1,x2,y2, or line:x1,y1,x2,y2'],
  [{ decision: 'set', goal: { do: 'clear_floor', where: 'rect:2147483648,0,0,0' } }, 'clear_floor where must be tile:x,y, rect:x1,y1,x2,y2, or line:x1,y1,x2,y2'],
  [{ decision: 'set', goal: { do: 'clear_floor', where: 'rect:0,0,50000,50000' } }, 'clear_floor where must be tile:x,y, rect:x1,y1,x2,y2, or line:x1,y1,x2,y2'],
  [{ decision: 'set', goal: { do: 'clear_floor', where: 'tile:4,5', angle: 90 } }, 'clear_floor takes where and optional item only'],
];
for (const step of [{ do: 'store' }, { do: 'store', where: 'base' }, { do: 'store', where: 'base:main' }, { do: 'store', item: 'Wood' }]) {
  const a = { decision: 'set', plan: [{ do: 'home' }, step, { do: 'use', item: 'Mushroom' }], lock: { Mushroom: 1 } };
  const before = JSON.stringify(a);
  ok(shape(a) === null && JSON.stringify(a) === before, 'preserve store form and lock in home/store/use: ' + JSON.stringify(step));
}
for (const slot of [0, 7]) {
  const take = { do: 'take', item: 'Wood', where: 'chest:4,5', slot };
  const single = { decision: 'set', goal: { ...take } };
  const plan = { decision: 'set', plan: [{ ...take }, { do: 'store', item: 'Wood', slot: 11 }] };
  ok(shape(single) === null && single.goal.slot === slot && shape(plan) === null
    && plan.plan[0].slot === slot && plan.plan[1].slot === 11, 'take chest slot ' + slot + ' survives independently of the store bag slot');
}
ok(shape({ decision: 'set', goal: { do: 'take', slot: 0 } }) === 'take needs item',
  'take chest slot does not replace item');
{
  const bare = { decision: 'set', goal: { do: 'hold' }, say: '잠깐 기다릴게', order: 'follow' };
  const dropsBare = [];
  ok(shape(bare, [], dropsBare) === null && bare.decision === 'hold' && !('goal' in bare) && bare.say === '잠깐 기다릴게' && bare.order === 'follow'
    && dropsBare.length === 1 && dropsBare[0].includes('decision "hold"') && dropsBare[0].includes('item 필수'),
    'bare set goal.do:"hold" normalizes to decision:"hold" with drop notice', JSON.stringify({ bare, dropsBare }));

  const bareNulls = { decision: 'set', goal: { do: 'hold', item: null, slot: null, where: null } };
  const dropsNulls = [];
  ok(shape(bareNulls, [], dropsNulls) === null && bareNulls.decision === 'hold' && !('goal' in bareNulls) && dropsNulls.length === 1,
    'set goal.do:"hold" with only null extra fields normalizes to decision:"hold"', JSON.stringify({ bareNulls, dropsNulls }));

  ok(shape({ decision: 'set', goal: { do: 'hold', slot: 11 } }) === 'hold needs item'
    && shape({ decision: 'set', goal: { do: 'hold', where: 'hand' } }) === 'hold needs item'
    && shape({ decision: 'set', goal: { do: 'hold', count: 1 } }) === 'hold needs item'
    && shape({ decision: 'set', plan: [{ do: 'hold' }] }) === 'plan[0]: hold needs item',
    'goal.do:"hold" with other non-null args or inside plan stays rejected as hold needs item');

  const validHold = { decision: 'set', goal: { do: 'hold', item: 'CopperMiningPick', slot: 11 } };
  const dropsValid = [];
  ok(shape(validHold, [], dropsValid) === null && validHold.decision === 'set' && validHold.goal?.item === 'CopperMiningPick' && validHold.goal?.slot === 11 && dropsValid.length === 0,
    'valid goal.do:"hold" with item stays set without normalization', JSON.stringify({ validHold, dropsValid }));
}
const shapeBad = SHAPE.filter(([a, want]) => shape(a) !== want);
ok(!shapeBad.length, `shape() table (${SHAPE.length} cases)`, shapeBad.map(([a, w]) => `${JSON.stringify(a)}: ${shape(a)} != ${w}`).join('; '));
{ const a = { decision: 'keep', order: 'later' }; shape(a); ok(!('order' in a), 'shape() drops an order outside follow/defer/drop/done (검수 작은 지적 2)'); }
{ const a = { decision: 'keep', say: '체력 80이야', order: 'answered' }; ok(shape(a) === null && a.order === 'answered', 'shape() keeps order answered (실게임3 M2)'); }
{ const a = { decision: 'keep', valuable: { CopperOre: false, TinOre: true, Bad: 'yes', 'x y': true } }; ok(shape(a) === null && a.valuable.CopperOre === false && a.valuable.TinOre === true && !('Bad' in a.valuable) && !('x y' in a.valuable), 'shape() keeps boolean valuable-kind changes and drops bad entries (2026-11-08)'); }
{ const a = { decision: 'keep', valuable: ['CopperOre'] }; ok(shape(a) === null && !('valuable' in a), 'shape() drops a non-object valuable field'); }
// lock — booleans and whole 0 … 9999 kept, bad names / values dropped, a non-object or an empty one dropped; an answer without it as before
{ const a = { decision: 'set', goal: { do: 'explore' }, lock: { BombPepperSeed: true, Torch: false, StoneskinPotion: 1, Mushroom: 0, Bad: 'yes', Neg: -1, Half: 1.5, Big: 10000, 'x y': true, '3Bomb': 1 } };
  ok(shape(a) === null && JSON.stringify(a.lock) === '{"BombPepperSeed":true,"Torch":false,"StoneskinPotion":1,"Mushroom":0}', 'shape() keeps lock true / false / 0 … 9999 and drops bad names and values', JSON.stringify(a.lock)); }
{ const a = { decision: 'keep', lock: ['Torch'] }; const b = { decision: 'hold', lock: { Bad: 'x' } }; const c = { decision: 'keep', say: '네' }; const c0 = JSON.stringify(c);
  ok(shape(a) === null && !('lock' in a) && shape(b) === null && !('lock' in b) && shape(c) === null && JSON.stringify(c) === c0, 'shape() drops a non-object or all-bad lock; an answer without lock is as before'); }
{ const a = { decision: 'keep', stash: { Torch: true } }; ok(shape(a) === null && !('lock' in a), 'shape() never reads stash as lock'); }
// 안 쓰는 물건 정리 X6 (2026-11-19, design.md 4-3): gear — u keys with keep / share / unused (case and spaces off), bad keys / values dropped, a non-object or an empty one dropped; an answer without it as before
{ const a = { decision: 'keep', gear: { u1: 'unused', u2: ' Keep ', u3: 'SHARE', u4: 'drop', u5: true, x1: 'keep', u1234: 'keep', u: 'keep' } };
  ok(shape(a) === null && JSON.stringify(a.gear) === '{"u1":"unused","u2":"keep","u3":"share"}', 'shape() keeps gear keep / share / unused (lower case) and drops bad keys and values (X6)', JSON.stringify(a.gear)); }
{ const a = { decision: 'keep', gear: ['u1'] }; const b = { decision: 'set', goal: { do: 'explore' }, gear: { u1: 'yes' } }; const c = { decision: 'hold', say: '네' }; const c0 = JSON.stringify(c);
  ok(shape(a) === null && !('gear' in a) && shape(b) === null && !('gear' in b) && shape(c) === null && JSON.stringify(c) === c0, 'shape() drops a non-object or all-bad gear; an answer without gear is as before (X6)'); }
// 2026-11-11 기억 연결: "about" — memory keys only; a bad part goes, the answer stays
{ const a = { decision: 'keep', about: [' n:CopperOre ', 'o:3050', 'area:Slime', 'p:Luminous'] }; ok(shape(a) === null && JSON.stringify(a.about) === '["n:CopperOre","o:3050","area:Slime","p:Luminous"]', 'shape() keeps about keys (o: / n: / area: / p:), trimmed', JSON.stringify(a.about)); }
{ const a = { decision: 'keep', say: '응', about: 'n:CopperOre' }; ok(shape(a) === null && !('about' in a) && a.say === '응', 'shape() drops an about that is not a list, the answer stays'); }
{ const a = { decision: 'keep', about: null }; ok(shape(a) === null && !('about' in a), 'shape() drops a null about'); }
{ const a = { decision: 'keep', about: ['tile:1,2', 'g:gather:Wood', 'CopperOre', 'o:abc', 'n:', 'area: ', 7, null, { k: 1 }, 'n:' + 'x'.repeat(59)] }; ok(shape(a) === null && !('about' in a), 'shape() drops about entries outside the four prefixes, without a name, not strings or over 60 characters; none left = no field', JSON.stringify(a.about)); }
{ const a = { decision: 'keep', about: ['n:A', 'n:A', ' n:A', 'n:B', 'n:C', 'n:D', 'n:E', 'n:F', 'n:G'] }; ok(shape(a) === null && JSON.stringify(a.about) === '["n:A","n:B","n:C","n:D","n:E","n:F"]', 'shape() keeps each about key once and the first six', JSON.stringify(a.about)); }
{ const a = { decision: 'keep', about: ['n:' + 'x'.repeat(58), 'n:' + 'x'.repeat(59)] }; ok(shape(a) === null && a.about.length === 1 && a.about[0].length === 60, 'shape() keeps a 60-character about key and drops a 61-character one'); }
// one form per key, the same on both sides (the mod's AIPlanProtocol.AboutKey): the white space after the prefix goes, o: loses leading zeros, the same key in two spellings is one
{ const a = { decision: 'keep', about: ['p: Luminous', 'p:Luminous', 'o:007', 'o:7', ' area:\u0085Slime\u0085', 'n:a\u0085'] }; ok(shape(a) === null && JSON.stringify(a.about) === '["p:Luminous","o:7","area:Slime","n:a"]', 'shape() makes each about key one form (p: Luminous, o:007, U+0085 around the name) and keeps it once', JSON.stringify(a.about)); }
{ const a = { decision: 'keep', about: ['o:000', 'o:0', 'o: 12', 'o:1 2', 'o:-1', 'o:1.0', 'n:\u0085', 'p:\u00A0', 'N:Wood', 'O:1'] }; ok(shape(a) === null && JSON.stringify(a.about) === '["o:0","o:12"]', 'shape(): o: is digits only (o:000 = o:0); a name of white space only and an upper-case prefix are dropped', JSON.stringify(a.about)); }
{ const a = { decision: 'keep', about: ['p:' + ' '.repeat(70) + 'Mira', 'n:Copper Ore'] }; ok(shape(a) === null && JSON.stringify(a.about) === '["p:Mira","n:Copper Ore"]', 'shape(): the 60 characters are counted after the white space is gone; white space inside a name stays', JSON.stringify(a.about)); }
// 2026-11-08 목표계층: step (count | stop) and extra (the whole secondary-goal list, no caps). Review 작은 것 3: a bad
// step / extra part is dropped and the answer stays (the game drops bad extra entries the same way).
{
  const S = [
    // [answer, step after shape() (undefined = no step), extra items after shape() (undefined = no extra field)]
    [{ decision: 'keep', step: { count: 20 } }, { count: 20 }, undefined],
    [{ decision: 'keep', step: { stop: true } }, { stop: true }, undefined],
    [{ decision: 'keep', step: { count: 999999 } }, { count: 999999 }, undefined],   // no quantity cap
    [{ decision: 'keep', step: null }, undefined, undefined],
    [{ decision: 'keep', step: { count: 0 } }, undefined, undefined],
    [{ decision: 'keep', step: { count: 2.5 } }, undefined, undefined],
    [{ decision: 'keep', step: { count: '5' } }, undefined, undefined],
    [{ decision: 'keep', step: { stop: false } }, undefined, undefined],
    [{ decision: 'keep', step: { count: 20, stop: false } }, { count: 20 }, undefined],   // review 작은 것 3: stop:false is ignored
    [{ decision: 'keep', step: { count: 3, stop: true } }, undefined, undefined],
    [{ decision: 'keep', step: {} }, undefined, undefined],
    [{ decision: 'keep', step: { more: 3, count: 4 } }, { count: 4 }, undefined],
    [{ decision: 'keep', step: [3] }, undefined, undefined],
    [{ decision: 'keep', extra: [] }, undefined, []],
    [{ decision: 'keep', extra: [{ item: 'Wood', count: 30, why: '횃불' }, { item: 'TinOre', count: 12 }] }, undefined, ['Wood', 'TinOre']],
    [{ decision: 'set', goal: { do: 'gather', item: 'CopperOre', count: 8 }, extra: Array.from({ length: 12 }, (_, i) => ({ item: 'Item' + i, count: 1000 })) }, undefined, Array.from({ length: 12 }, (_, i) => 'Item' + i)],   // no list cap
    [{ decision: 'keep', extra: { item: 'Wood', count: 3 } }, undefined, undefined],
    [{ decision: 'keep', extra: ['Wood', { item: 'TinOre', count: 2 }] }, undefined, ['TinOre']],
    [{ decision: 'keep', extra: [{ item: 'Wood ore', count: 3 }, { item: 'Wood', count: 3 }] }, undefined, ['Wood']],
    [{ decision: 'keep', extra: [{ item: 'Wood', count: 0 }] }, undefined, undefined],   // every entry bad: unchanged, never cleared
    [{ decision: 'keep', extra: [{ item: 'Wood', count: 3, why: 5 }] }, undefined, ['Wood']],
    [{ decision: 'keep', extra: [{ item: 'Wood', count: 3 }, { item: 'Wood', count: 4 }] }, undefined, ['Wood']],
  ];
  const bad = [];
  for (const [a, wantStep, wantExtra] of S) {
    const err = shape(a);
    const gotExtra = a.extra === undefined ? undefined : a.extra.map(e => e.item);
    if (err !== null || JSON.stringify(a.step) !== JSON.stringify(wantStep) || JSON.stringify(gotExtra) !== JSON.stringify(wantExtra)) bad.push(`${JSON.stringify(a)} err=${err}`);
  }
  ok(!bad.length, `shape() step/extra table (${S.length} cases): bad parts dropped, the answer kept`, bad.join("; "));
  const a = { decision: 'keep', step: null, extra: null }; shape(a);
  ok(!('step' in a) && !('extra' in a), 'shape() drops null step/extra (no field)');
  const b = { decision: 'set', goal: { do: 'gather', item: 'Wood', count: 5 }, say: '가자', step: { count: 0 }, extra: [{ item: 5 }] };
  ok(shape(b) === null && b.goal.item === 'Wood' && b.say === '가자' && !('step' in b) && !('extra' in b), 'a bad step / extra does not throw away the set, say and order (review 작은 것 3)');
}
// 실기 D7 (2026-11-09): avoid — the whole avoid-zone list, kept until changed; [] clears; bad entries go, an all-bad list
// is left out (unchanged), like extra
{
  const S = [
    // [answer, avoid places after shape() (undefined = no avoid field)]
    [{ decision: 'keep', avoid: [{ at: 'tile:54,5', r: 6, why: '브루트에게 두 번 쓰러짐' }] }, ['tile:54,5']],
    [{ decision: 'keep', avoid: [] }, []],
    [{ decision: 'set', goal: { do: 'explore' }, avoid: [{ at: 'tile:1,2', r: 3 }, { at: 'ore:CopperOre@56,10', r: 4, why: 'x' }] }, ['tile:1,2', 'ore:CopperOre@56,10']],
    [{ decision: 'keep', avoid: null }, undefined],
    [{ decision: 'keep', avoid: { at: 'tile:1,2', r: 3 } }, undefined],
    [{ decision: 'keep', avoid: [{ at: 'tile:1,2', r: 0 }] }, undefined],   // every entry bad: unchanged, never cleared
    [{ decision: 'keep', avoid: [{ at: 'tile:1,2', r: 2.5 }, { at: 'tile:3,4', r: 2 }] }, ['tile:3,4']],
    [{ decision: 'keep', avoid: [{ at: '', r: 2 }, 'tile:1,1', { r: 2 }, { at: 'tile:3,4', r: 2 }] }, ['tile:3,4']],
    [{ decision: 'keep', avoid: [{ at: 'tile:3,4', r: 2 }, { at: 'tile:3,4', r: 5 }] }, ['tile:3,4']],
  ];
  const bad = [];
  for (const [a, want] of S) {
    const err = shape(a);
    const got = a.avoid === undefined ? undefined : a.avoid.map(e => e.at);
    if (err !== null || JSON.stringify(got) !== JSON.stringify(want)) bad.push(`${JSON.stringify(a)} err=${err}`);
  }
  ok(!bad.length, `shape() avoid table (${S.length} cases): bad entries dropped, [] clears, all-bad unchanged`, bad.join('; '));
  const c = { decision: 'keep', avoid: [{ at: 'tile:1,2', r: 3, why: 7, extra: 1 }] }; shape(c);
  ok(JSON.stringify(c.avoid) === '[{"at":"tile:1,2","r":3}]', 'shape() drops a non-string why and unknown keys of an avoid entry', JSON.stringify(c.avoid));
}
// 문구 BC L20 (2026-11-25): every avoid / extra / step part shape() takes out is one line in drops (→ shape_dropped → the
// mod's last_answer_rejected); a good answer gives none, and the third argument is optional (the answer shaped the same)
{
  const D = [
    // [answer, the drop lines expected]
    [{ decision: 'keep', step: { count: 20 }, extra: [{ item: 'Wood', count: 3 }], avoid: [{ at: 'tile:1,2', r: 3, why: 'x' }] }, []],
    [{ decision: 'keep', step: { count: 20, stop: false } }, []],   // stop: false is no drop line (it means nothing)
    [{ decision: 'keep', step: { stop: false } }, []],   // 검수 사소 3: nor {"stop": false} alone (the step goes, no line)
    [{ decision: 'keep', step: { ['k'.repeat(100)]: 1, count: 2 } }, [`step의 ${'k'.repeat(80)}… 칸 뺌(step은 count나 stop만 받음)`]],   // 검수 사소 2: a step key cut too
    [{ decision: 'keep', avoid: [{ at: 'tile:1,2', r: 3, why: 7, extra: 1 }] }, []],   // a non-string why / unknown key of an entry: the entry stays
    [{ decision: 'keep', step: { count: 3, stop: true } }, ['step {"count":3,"stop":true} 통째로 뺌(count와 stop을 함께 줌: 둘 가운데 하나만)']],
    [{ decision: 'keep', step: { count: 2.5 } }, ['step.count 2.5 뺌(1 이상의 정수여야 함)', 'step {"count":2.5} 통째로 뺌(남은 칸 없음: {"count": N} 또는 {"stop": true})']],
    [{ decision: 'keep', step: { count: '5' } }, ['step.count "5" 뺌(1 이상의 정수여야 함)', 'step {"count":"5"} 통째로 뺌(남은 칸 없음: {"count": N} 또는 {"stop": true})']],
    [{ decision: 'keep', step: { more: 3, count: 4 } }, ['step의 more 칸 뺌(step은 count나 stop만 받음)']],
    [{ decision: 'keep', step: { stop: 'true' } }, ['step.stop "true" 뺌(true만 받음)', 'step {"stop":"true"} 통째로 뺌(남은 칸 없음: {"count": N} 또는 {"stop": true})']],
    [{ decision: 'keep', step: [3] }, ['step [3] 뺌(객체가 아님: {"count": N} 또는 {"stop": true})']],
    [{ decision: 'keep', extra: { item: 'Wood', count: 3 } }, ['extra {"item":"Wood","count":3} 뺌(목록이 아님: [{"item", "count", "why"}] 꼴)']],
    [{ decision: 'keep', extra: ['Wood', { item: '나무', count: 2 }, { item: 'Wood', count: 0 }, { item: 'Tin', count: 2 }, { item: 'Tin', count: 3 }] },
      ['extra[0] "Wood" 뺌(객체가 아님)', 'extra[1] {"item":"나무","count":2} 뺌(item은 영문자로 시작하고 영문·숫자·_만 쓰는 ObjectID 이름)', 'extra[2] {"item":"Wood","count":0} 뺌(count는 1 이상의 정수)', 'extra[4] {"item":"Tin","count":3} 뺌(같은 item이 앞에 있음)']],
    [{ decision: 'keep', extra: [{ item: 'Wood', count: 1.5 }] }, ['extra[0] {"item":"Wood","count":1.5} 뺌(count는 1 이상의 정수)', 'extra의 모든 항목이 잘못되어 보조 목표를 바꾸지 않음']],
    [{ decision: 'keep', avoid: 'tile:1,2' }, ['avoid "tile:1,2" 뺌(목록이 아님: [{"at", "r", "why"}] 꼴)']],
    [{ decision: 'keep', avoid: [{ at: ' ', r: 2 }, { at: 'tile:1,2', r: '3' }, { at: 'tile:3,4', r: 2 }, { at: ' tile:3,4', r: 5 }] },
      ['avoid[0] {"at":" ","r":2} 뺌(at은 비지 않은 장소 글)', 'avoid[1] {"at":"tile:1,2","r":"3"} 뺌(r은 1 이상의 정수)', 'avoid[3] {"at":" tile:3,4","r":5} 뺌(같은 at이 앞에 있음)']],
    [{ decision: 'keep', avoid: [{ at: 'tile:1,2', r: 0 }] }, ['avoid[0] {"at":"tile:1,2","r":0} 뺌(r은 1 이상의 정수)', 'avoid의 모든 항목이 잘못되어 피할 곳을 바꾸지 않음']],
    [{ decision: 'keep', extra: [{ item: 'W'.repeat(100), count: 1 }] }, [`extra[0] ${JSON.stringify({ item: 'W'.repeat(100), count: 1 }).slice(0, 80)}… 뺌(item은 영문자로 시작하고 영문·숫자·_만 쓰는 ObjectID 이름)`, 'extra의 모든 항목이 잘못되어 보조 목표를 바꾸지 않음']],
  ];
  const bad = [];
  for (const [a, want] of D) {
    const twin = JSON.parse(JSON.stringify(a)), drops = [];
    const err = shape(a, [], drops); shape(twin);
    if (err !== null || !same(drops, want) || !same(a, twin)) bad.push(`${JSON.stringify(twin)}: ${JSON.stringify(drops)}`);
  }
  ok(!bad.length, `L20: shape() names every avoid / extra / step drop (${D.length} cases), the answer shaped as without drops`, bad.join('; '));
  // 검수 사소 2: dropsText — none: undefined; up to 8 lines joined; more: the first 8 and '외 n개' (500 bad extra entries stay short)
  const many = []; shape({ decision: 'keep', extra: Array.from({ length: 500 }, () => 0) }, [], many);
  const t8 = dropsText(['a', 'b', 'c', 'd', 'e', 'f', 'g', 'h']), tMany = dropsText(many);
  ok(dropsText([]) === undefined && dropsText(undefined) === undefined && t8 === 'a / b / c / d / e / f / g / h' && dropsText(['a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j']) === 'a / b / c / d / e / f / g / h / 외 2개'
    && many.length === 501 && tMany.split(' / ').length === 9 && tMany.endsWith(' / 외 493개') && tMany.length < 400,
    'L20 사소 2: shape_dropped keeps at most 8 drop lines, then says how many more', `${many.length} lines → ${tMany.length} chars`);
}
// order / orders / valuable / lock / gear / gone / base: every part shape() takes out is one line in drops too (→ shape_dropped); good
// values stay as they were and give no line; the answer is shaped the same with or without drops
{
  const OW = '값은 follow·defer·drop·done·answered 가운데 하나', NW = '영문자로 시작하고 영문·숫자·_만 쓰는 ObjectID 이름';
  const D = [
    // [answer, the drop lines expected, the fields after shape() (only those named)]
    [{ decision: 'keep', order: 'done', orders: { 3: 'defer' }, valuable: { CopperOre: false }, lock: { Torch: 2 }, gear: { u1: ' Keep ' }, base: [{ do: 'add_outpost', at: 'here' }] }, [],
      { order: 'done', orders: { 3: 'defer' }, valuable: { CopperOre: false }, lock: { Torch: 2 }, gear: { u1: 'keep' }, base: [{ do: 'add_outpost', at: 'here' }] }],
    [{ decision: 'keep', order: null, orders: null, base: null }, [], { order: undefined, orders: undefined, base: undefined }],   // null: no field, no line
    [{ decision: 'keep', order: 'later' }, [`order "later" 뺌(${OW}: order 없는 답으로 처리됨)`], { order: undefined }],
    [{ decision: 'keep', order: 'Follow', say: '응' }, [`order "Follow" 뺌(${OW}: order 없는 답으로 처리됨)`], { order: undefined, say: '응' }],
    // hold with a bad order (a case-only slip too): the bridge says only that the answer goes on without it (the mod's hold with no order puts the instruction off)
    [{ decision: 'hold', order: 'Defer', orders: { 5: 'later' }, say: '잠깐 기다릴게' }, [`order "Defer" 뺌(${OW}: order 없는 답으로 처리됨)`, `orders의 "5": "later" 뺌(${OW}: 그 id 없는 답으로 처리됨)`], { order: undefined, orders: undefined, say: '잠깐 기다릴게' }],
    [{ decision: 'keep', order: 3 }, [`order 3 뺌(${OW}: order 없는 답으로 처리됨)`], { order: undefined }],
    [{ decision: 'keep', orders: ['follow'] }, ['orders ["follow"] 뺌(객체가 아님: {"<id>": "follow"} 꼴)'], { orders: undefined }],
    [{ decision: 'keep', orders: { 1: 'follow', x: 'drop', 0: 'done', 2: 'later' } },
      ['orders의 "0": "done" 뺌(id는 state.work.host_orders의 지시 번호)', `orders의 "2": "later" 뺌(${OW}: 그 id 없는 답으로 처리됨)`, 'orders의 "x": "drop" 뺌(id는 state.work.host_orders의 지시 번호)'], { orders: { 1: 'follow' } }],
    [{ decision: 'keep', valuable: ['CopperOre'] }, ['valuable ["CopperOre"] 뺌(객체가 아님: {"<ObjectID>": true|false} 꼴)'], { valuable: undefined }],
    [{ decision: 'keep', valuable: { TinOre: true, 'x y': true, Bad: 'yes' } }, [`valuable의 "x y": true 뺌(${NW})`, 'valuable의 "Bad": "yes" 뺌(값은 true나 false)'], { valuable: { TinOre: true } }],
    [{ decision: 'keep', lock: 'Torch' }, ['lock "Torch" 뺌(객체가 아님: {"<품목>": 남길 수|true|false} 꼴)'], { lock: undefined }],
    [{ decision: 'keep', lock: { Torch: false, Neg: -1, Big: 10000, '3Bomb': 1 } },
      ['lock의 "Neg": -1 뺌(값은 남길 수(0~9999 정수)·true·false)', 'lock의 "Big": 10000 뺌(값은 남길 수(0~9999 정수)·true·false)', `lock의 "3Bomb": 1 뺌(${NW})`], { lock: { Torch: false } }],
    [{ decision: 'keep', gear: ['u1'] }, ['gear ["u1"] 뺌(객체가 아님: {"u1": "keep"|"share"|"unused"} 꼴)'], { gear: undefined }],
    [{ decision: 'keep', gear: { u1: 'yes', x1: 'keep' } }, ['gear의 "u1": "yes" 뺌(값은 keep·share·unused)', 'gear의 "x1": "keep" 뺌(번호는 tidy_ask.gear의 u1 꼴)'], { gear: undefined }],
    // T19 · L2: gone — f numbers with forget (case and spaces off; leave is no value), the rest of the answer as it was
    [{ decision: 'set', goal: { do: 'explore' }, gone: { f12: ' Forget ', f7: 'leave', F3: 'forget', f1234567: 'forget', f: 'forget', f2: true } },
      ['gone의 "f7": "leave" 뺌(값은 forget)', 'gone의 "F3": "forget" 뺌(번호는 state.world.base_gone의 f12 꼴)', 'gone의 "f1234567": "forget" 뺌(번호는 state.world.base_gone의 f12 꼴)', 'gone의 "f": "forget" 뺌(번호는 state.world.base_gone의 f12 꼴)', 'gone의 "f2": true 뺌(값은 forget)'],
      { gone: { f12: 'forget' }, goal: { do: 'explore' } }],
    [{ decision: 'keep', gone: ['f12'] }, ['gone ["f12"] 뺌(객체가 아님: {"f12": "forget"} 꼴)'], { gone: undefined }],
    [{ decision: 'keep', gone: { f1: 'no' } }, ['gone의 "f1": "no" 뺌(값은 forget)'], { gone: undefined }],
    [{ decision: 'keep', order: 'done', base: 'add_outpost' }, ['base "add_outpost" 뺌(목록이 아님: [{"do", "at"}] 꼴)'], { order: 'done', base: undefined }],
    [{ decision: 'keep', order: 'done', base: { do: 'fly' } }, ['base {"do":"fly"} 뺌(do는 move_main·add_outpost·remove_outpost·area_stop·area_start·area_redo)'], { base: undefined }],
    [{ decision: 'keep', order: 'done', base: [{ do: 'area_redo', note: '남쪽 굴' }, 'x', { do: 'move_main', at: ' ' }, { at: 'here' }] },
      ['base[1] "x" 뺌(객체가 아님)', 'base[2] {"do":"move_main","at":" "} 뺌(at은 비지 않은 장소 글)', 'base[3] {"at":"here"} 뺌(do는 move_main·add_outpost·remove_outpost·area_stop·area_start·area_redo)'],
      { base: [{ do: 'area_redo', note: '남쪽 굴' }] }],
    [{ decision: 'keep', order: 'done', base: [{ do: 'area_redo', note: 5, why: 'x' }] },
      ['base[0]의 알 수 없는 칸 "why" 뺌(쓸 수 있는 칸: do·at·note)', 'base[0]의 note 5 뺌(글자가 아님)'], { base: [{ do: 'area_redo' }] }],
    ...[null, undefined, '', ' '].map(note => [{ decision: 'keep', base: { do: 'area_redo', note } },
      note == null ? [] : [`base의 note "${note}" 뺌(비지 않은 글자)`], { base: [{ do: 'area_redo' }] }]),
    ...['가'.repeat(120), '가'.repeat(119) + '😀'].flatMap(note => ['', 'x'].map(tail => [
      { decision: 'keep', base: { do: 'area_redo', note: ' ' + note + tail + ' ' } },
      tail ? ['base의 note는 앞 120자만 유지했고 초과분은 잘림'] : [], { base: [{ do: 'area_redo', note }] }])),
    ...['x', null].map(note => [{ decision: 'keep', base: { do: 'area_stop', note } },
      ['base의 알 수 없는 칸 "note" 뺌(쓸 수 있는 칸: do·at)'], { base: [{ do: 'area_stop' }] }]),
    [{ decision: 'keep', about: null }, [], { about: undefined }],
    [{ decision: 'keep', about: ['n:A', 'n: A', 'o:007', 'o:7'] }, [], { about: ['n:A', 'o:7'] }],
    [{ decision: 'keep', about: 'n:A' }, ['about "n:A" 뺌(목록이 아님: ["o:번호", "n:이름", "area:바이옴", "p:이름"] 꼴)'], { about: undefined }],
    [{ decision: 'keep', about: [1, 'N:a', 'p: ', 'o:1a', 'n:' + '가'.repeat(59)] },
      ['about[0] 1 뺌(글자가 아님)', 'about[1] "N:a" 뺌(접두사는 o:·n:·area:·p: 가운데 하나)', 'about[2] "p: " 뺌(접두사 뒤 이름이 비어 있음)',
        'about[3] "o:1a" 뺌(o: 뒤는 숫자만 씀)', `about[4] "n:${'가'.repeat(59)}" 뺌(60자 초과)`], { about: undefined }],
    [{ decision: 'keep', about: ['n:A', 'n:B', 'n:C', 'n:D', 'n:E', 'n:F', 'n:G', 'n:G', 'o:007', 'o:7'] },
      ['about[6] "n:G" 뺌(최대 6개까지만 받음)', 'about[8] "o:007" 뺌(최대 6개까지만 받음)'], { about: ['n:A', 'n:B', 'n:C', 'n:D', 'n:E', 'n:F'] }],
    [{ decision: 'keep', about: ['x'.repeat(78) + '😀z'] }, [`about[0] "${'x'.repeat(78)}😀… 뺌(접두사는 o:·n:·area:·p: 가운데 하나)`], { about: undefined }],
  ];
  const bad = [];
  for (const [a, wantDrops, wantFields] of D) {
    const twin = JSON.parse(JSON.stringify(a)), drops = [];
    const err = shape(a, [], drops); shape(twin);
    const fieldsOk = Object.entries(wantFields).every(([k, v]) => same(a[k], v));
    if (err !== null || !same(drops, wantDrops) || !same(a, twin) || !fieldsOk) bad.push(`${JSON.stringify(a)}: ${JSON.stringify(drops)}`);
  }
  ok(!bad.length, `shape() names every order / orders / valuable / lock / gear / gone / base drop (${D.length} cases); good values kept, no line`, bad.join('; '));
}
// 제작쪽 실기결함 2 (2026-11-13): base — the world's base actions the host asked for; bad entries go, nothing left = no field
{
  const S = [
    // [answer, base after shape() (undefined = no base field)]
    [{ decision: 'keep', order: 'done', base: [{ do: 'add_outpost' }] }, [{ do: 'add_outpost' }]],
    [{ decision: 'keep', order: 'done', base: { do: 'move_main', at: 'host' } }, [{ do: 'move_main', at: 'host' }]],   // one object = one action
    [{ decision: 'set', goal: { do: 'explore' }, order: 'follow', base: [{ do: 'remove_outpost', at: 'tile:-30,31', why: 'x' }, { do: 'fly' }] }, [{ do: 'remove_outpost', at: 'tile:-30,31' }]],
    [{ decision: 'keep', base: [{ do: 'add_outpost', at: '' }, 'add_outpost', { at: 'here' }] }, undefined],
    [{ decision: 'keep', base: [] }, undefined],
    [{ decision: 'keep', base: null }, undefined],
    [{ decision: 'keep', base: 'add_outpost' }, undefined],
    [{ decision: 'keep', base: [{ do: 'move_main', at: null }] }, [{ do: 'move_main' }]],
    [{ decision: 'keep', order: 'done', base: [{ do: 'area_stop' }] }, [{ do: 'area_stop' }]],   // the base range recognition stopped (Core/AIBaseAreaStop.cs)
    [{ decision: 'keep', order: 'done', base: { do: 'area_start' } }, [{ do: 'area_start' }]],
    [{ decision: 'keep', order: 'done', base: [{ do: 'area_redo', note: '  남쪽 굴도 기지라고 함 ', why: 'x' }] }, [{ do: 'area_redo', note: '남쪽 굴도 기지라고 함' }]],   // judged again with the gist of the host's words
    [{ decision: 'keep', order: 'done', base: [{ do: 'area_redo', note: '가'.repeat(130) }] }, [{ do: 'area_redo', note: '가'.repeat(120) }]],   // the note 120 chars at most
    [{ decision: 'keep', order: 'done', base: [{ do: 'area_redo', note: '   ' }, { do: 'area_redo', note: 5 }] }, [{ do: 'area_redo' }, { do: 'area_redo' }]],   // an empty or not-string note goes
    [{ decision: 'keep', order: 'done', base: [{ do: 'move_main', note: '여기' }] }, [{ do: 'move_main' }]],   // a note only on area_redo
  ];
  const bad = [];
  for (const [a, want] of S) {
    const err = shape(a);
    if (err !== null || JSON.stringify(a.base) !== JSON.stringify(want)) bad.push(`${JSON.stringify(a)} err=${err}`);
  }
  ok(!bad.length, `shape() base table (${S.length} cases): move_main / add_outpost / remove_outpost / area_stop / area_start / area_redo with an optional at (area_redo: a note, trimmed, 120 chars); bad entries and other keys dropped`, bad.join('; '));
}
// farm_plan — any member asks for the farm plan made again; "again" (or true) kept as "again", else dropped and told
{
  const S = [
    // [answer, farm_plan after shape() (undefined = no field), told]
    [{ decision: 'keep', farm_plan: 'again' }, 'again', false],
    [{ decision: 'keep', farm_plan: ' Again ' }, 'again', false],
    [{ decision: 'set', goal: { do: 'explore' }, farm_plan: true }, 'again', false],
    [{ decision: 'keep', farm_plan: null }, undefined, false],
    [{ decision: 'keep', farm_plan: false }, undefined, false],
    [{ decision: 'keep', farm_plan: 'now' }, undefined, true],
    [{ decision: 'keep', farm_plan: { do: 'again' } }, undefined, true],
  ];
  const bad = [];
  for (const [a, want, told] of S) {
    const drops = [];
    const err = shape(a, [], drops);
    if (err !== null || a.farm_plan !== want || (drops.some(d => d.startsWith('farm_plan')) !== told)) bad.push(`${JSON.stringify(a)} err=${err} drops=${drops.join('|')}`);
  }
  ok(!bad.length, `shape() farm_plan table (${S.length} cases): "again" or true kept as "again", null/false no field, anything else dropped and told`, bad.join('; '));
}
// plan_pref: host base/farm preference updates and optional redesign request
{
  ok(PLAN_PREF_TEXT_MAX === 100, `PLAN_PREF_TEXT_MAX is 100 (${PLAN_PREF_TEXT_MAX})`);
  const P = [
    // [answer, expected plan_pref (undefined = deleted), expected drops]
    [{ decision: 'keep', plan_pref: { add: ['  북쪽에 밭 넓게  ', '하트베리 많이'], set: { ' P1 ': ' 작업실 동쪽 ' }, remove: [' P2 ', 'p999999999'], clear: true, redesign: ' Both ' } },
      { add: ['북쪽에 밭 넓게', '하트베리 많이'], set: { p1: '작업실 동쪽' }, remove: ['p2', 'p999999999'], clear: true, redesign: 'both' }, []],
    [{ decision: 'keep', plan_pref: { add: '  북쪽에 밭 넓게  ', remove: ' P2 ', redesign: 'BASE' } },
      { add: ['북쪽에 밭 넓게'], remove: ['p2'], redesign: 'base' }, []],
    [{ decision: 'keep', plan_pref: { redesign: ' farm ' } }, { redesign: 'farm' }, []],
    [{ decision: 'keep', plan_pref: null }, undefined, []],
    [{ decision: 'keep', plan_pref: {} }, undefined, []],
    [{ decision: 'keep', plan_pref: { clear: false, redesign: 'none' } }, undefined, []],
    [{ decision: 'keep', plan_pref: { clear: null, remove: null, set: null, add: null, redesign: false } }, undefined, []],
    [{ decision: 'keep', plan_pref: { redesign: '', add: [], remove: [], set: {} } }, undefined, []],
    [{ decision: 'keep', plan_pref: { redesign: ' NONE ' } }, undefined, []],
    [{ decision: 'keep', plan_pref: '북쪽에 밭' }, undefined, ['plan_pref "북쪽에 밭" 뺌(객체가 아님: {"add","set","remove","clear","redesign"} 꼴)']],
    [{ decision: 'keep', plan_pref: ['북쪽에 밭'] }, undefined, ['plan_pref ["북쪽에 밭"] 뺌(객체가 아님: {"add","set","remove","clear","redesign"} 꼴)']],
    [{ decision: 'keep', plan_pref: { add: ['북쪽', '', '   ', 7], remove: ['p1', 'p0', 'p01', 'p1000000000', 'x1', 5], set: { p1: '동쪽', p0: 'x', p2: ' ', p3: 5, bad: 'y' }, clear: 'true', redesign: 'all', extra: 1 } },
      { add: ['북쪽'], remove: ['p1'], set: { p1: '동쪽' } },
      [
        'plan_pref의 알 수 없는 칸 "extra" 뺌(쓸 수 있는 칸: clear·remove·set·add·redesign)',
        'plan_pref.clear "true" 뺌(true만 받음)',
        'plan_pref.remove[1] "p0" 뺌(번호는 p1 꼴)',
        'plan_pref.remove[2] "p01" 뺌(번호는 p1 꼴)',
        'plan_pref.remove[3] "p1000000000" 뺌(번호는 p1 꼴)',
        'plan_pref.remove[4] "x1" 뺌(번호는 p1 꼴)',
        'plan_pref.remove[5] 5 뺌(번호는 p1 꼴)',
        'plan_pref.set의 "p0": "x" 뺌(번호는 p1 꼴)',
        'plan_pref.set의 "p2": " " 뺌(비지 않은 글자)',
        'plan_pref.set의 "p3": 5 뺌(글자가 아님)',
        'plan_pref.set의 "bad": "y" 뺌(번호는 p1 꼴)',
        'plan_pref.add[1] "" 뺌(비지 않은 글자)',
        'plan_pref.add[2] "   " 뺌(비지 않은 글자)',
        'plan_pref.add[3] 7 뺌(글자가 아님)',
        'plan_pref.redesign "all" 뺌(값은 base·farm·both 가운데 하나)',
      ]],
    [{ decision: 'keep', say: '응', plan_pref: { add: 123, remove: { p1: true }, set: ['p1'], clear: 1, redesign: true } },
      undefined,
      [
        'plan_pref.clear 1 뺌(true만 받음)',
        'plan_pref.remove {"p1":true} 뺌(목록이나 문자열이 아님: ["p1"] 꼴)',
        'plan_pref.set ["p1"] 뺌(객체가 아님: {"p1": "내용"} 꼴)',
        'plan_pref.add 123 뺌(목록이나 문자열이 아님: ["내용"] 꼴)',
        'plan_pref.redesign true 뺌(값은 base·farm·both 가운데 하나)',
      ]],
    [{ decision: 'keep', plan_pref: { add: '   ', remove: 'bad' } },
      undefined,
      ['plan_pref.remove "bad" 뺌(번호는 p1 꼴)', 'plan_pref.add "   " 뺌(비지 않은 글자)']],
    ...['가'.repeat(100), '가'.repeat(99) + '😀'].flatMap((txt) => ['', 'x'].map((tail) => [
      { decision: 'keep', plan_pref: { add: ' ' + txt + tail + ' ', set: { p1: ' ' + txt + tail + ' ' } } },
      { add: [txt], set: { p1: txt } },
      tail ? [`plan_pref.set의 "p1"는 앞 ${PLAN_PREF_TEXT_MAX}자만 유지했고 초과분은 잘림`, `plan_pref.add는 앞 ${PLAN_PREF_TEXT_MAX}자만 유지했고 초과분은 잘림`] : [],
    ])),
    [{ decision: 'keep', plan_pref: { add: ['가'.repeat(105)] } },
      { add: ['가'.repeat(100)] },
      [`plan_pref.add[0]는 앞 ${PLAN_PREF_TEXT_MAX}자만 유지했고 초과분은 잘림`]],
  ];
  const bad = [];
  for (const [a, wantPref, wantDrops] of P) {
    const twin = JSON.parse(JSON.stringify(a)), drops = [];
    const err = shape(a, [], drops); shape(twin);
    if (err !== null || !same(a.plan_pref, wantPref) || !same(drops, wantDrops) || !same(a, twin)) {
      bad.push(`${JSON.stringify(twin)} -> pref=${JSON.stringify(a.plan_pref)} drops=${JSON.stringify(drops)}`);
    }
  }
  ok(!bad.length, `shape() plan_pref table (${P.length} cases): normal, single-string, partial drop, all-invalid, 100-codepoint truncation, redesign`, bad.join('; '));
  const keepSay = { decision: 'keep', say: '기억할게', plan_pref: { redesign: 'now' } };
  ok(shape(keepSay, [], []) === null && !('plan_pref' in keepSay) && keepSay.say === '기억할게', 'shape() all-invalid plan_pref is removed while keeping the rest of the answer');
}
{ const a = { decision: 'keep', say: null, why: null, problem: null, order: null }; ok(shape(a) === null && !('say' in a) && !('problem' in a) && !('order' in a) && !('why' in a), 'shape() drops JSON null text fields (재검수 작은 지적 5)'); }
{ const a = { decision: 'set', goal: { do: 'explore' }, order: 'answered', orders: { 1: 'follow', 2: 'later', x: 'drop', '0': 'done', 3: 'defer' } }; ok(shape(a) === null && JSON.stringify(a.orders) === '{"1":"follow","3":"defer"}', 'shape() keeps orders entries with an id and a known value (재검수 R3)', JSON.stringify(a.orders)); }
{ const a = { decision: 'keep', orders: ['follow'] }; const b = { decision: 'keep', orders: { x: 'drop' } }; ok(shape(a) === null && !('orders' in a) && shape(b) === null && !('orders' in b), 'shape() drops orders that is not an object or has nothing left'); }

// follow.where optional nonempty string
{
  const F = [
    [{ do: 'follow' }, null, undefined],
    [{ do: 'follow', where: null }, null, undefined],
    [{ do: 'follow', where: 'Claude' }, null, 'Claude'],
    [{ do: 'follow', where: ' Gemini ' }, null, 'Gemini'],
    [{ do: 'follow', where: '' }, 'follow where must be a nonempty string', ''],
    [{ do: 'follow', where: '   ' }, 'follow where must be a nonempty string', '   '],
    [{ do: 'follow', where: 123 }, 'follow where must be a nonempty string', 123],
  ];
  const bad = [];
  for (const [goal, wantErr, wantWhere] of F) {
    const a = { decision: 'set', goal: structuredClone(goal) };
    const err = shape(a);
    if (err !== wantErr || (wantErr === null && a.goal.where !== wantWhere)) bad.push(`${JSON.stringify(goal)} -> err=${err} where=${JSON.stringify(a.goal.where)}`);
  }
  ok(!bad.length, `follow.where shape table (${F.length} cases)`, bad.join('; '));
}

// coop: 7 ops, single object or array <= 2, to string or array, bad entries (including retired start) dropped non-fatally into drops
{
  const validOps = [
    { op: 'open', kind: 'escort', what: '무덤 같이 가자', to: 'Claude', need: 2, where: 'tile:10,-5' },
    { op: 'open', kind: 'HELP', what: '수프 2개 부탁', to: ['Claude', 'Grok', 'Claude'], need: 1, item: 'CookedSoup', count: 2 },
    { op: 'accept', id: 'c1', note: '바로 갈게' },
    { op: 'propose', id: 'c1', note: '1분 뒤 가능' },
    { op: 'propose', id: 'c1', note: '그럼 1분 뒤 보자', to: 'Grok' },
    { op: 'decline', id: 'c1', note: '지금 멀리 있음' },
    { op: 'notify', id: 'c1', note: '북쪽으로 우회하자' },
    { op: 'notify', id: 'c1', note: '기지에서 재정비하자', to: 'Gemini' },
    { op: 'notify', id: 'c1', note: '준비됐어', to: ['Gemini', 'Grok', 'Gemini'] },
    { op: 'done', id: 'c1', note: '무덤 열었어' },
    { op: 'cancel', id: 'c1', note: '취소할게' },
  ];
  const badValid = [];
  for (const op of validOps) {
    const a = { decision: 'keep', coop: structuredClone(op) }, drops = [];
    const err = shape(a, [], drops);
    if (err !== null || drops.length !== 0 || !Array.isArray(a.coop) || a.coop.length !== 1) badValid.push(`${JSON.stringify(op)} -> err=${err} drops=${JSON.stringify(drops)}`);
  }
  ok(!badValid.length, `coop valid 7 ops (${validOps.length} cases) normalize cleanly with 0 drops`, badValid.join('; '));
  for (const to of ['all', ['all']]) {
    const a = { decision: 'keep', coop: { op: 'notify', id: 'c1', note: '전원 철수', to } }, drops = [];
    ok(shape(a, [], drops) === null && drops.length === 0 && same(a.coop?.[0]?.to, ['all']),
      `coop notify to=${JSON.stringify(to)} preserves a single all token with 0 drops`);
  }
  {
    const a = { decision: 'keep', say: '같이 가자', coop: [{ op: 'start', id: 'c1' }, { op: 'notify', id: 'c1', note: '출발!' }] }, drops = [];
    const err = shape(a, [], drops);
    ok(err === null && a.decision === 'keep' && a.say === '같이 가자'
      && same(a.coop, [{ op: 'notify', id: 'c1', note: '출발!' }])
      && drops.length === 1 && drops[0].includes('op는 open·accept·propose·decline·notify·done·cancel'),
      'retired coop op start is dropped non-fatally while keeping decision, say, and other valid coop entries', JSON.stringify({ coop: a.coop, drops }));
  }
  {
    const a = { decision: 'keep', coop: { op: 'open', kind: 'escort', what: '동행', to: 'Claude' } };
    shape(a);
    ok(same(a.coop, [{ op: 'open', kind: 'escort', what: '동행', to: ['Claude'] }]), 'coop single object normalizes to 1-item array and string to -> array');
  }
  {
    const a = { decision: 'keep', say: '응', coop: [
      { op: 'accept', id: 'c1', extra_key: 'bad' },
      { op: 'open', kind: 'badkind', what: 'x' },
      { op: 'done', id: 'c2' },
      { op: 'cancel', id: 'c3' },
    ] };
    const drops = [];
    const err = shape(a, [], drops);
    ok(err === null && a.say === '응' && a.coop.length === 2
      && same(a.coop, [{ op: 'accept', id: 'c1' }, { op: 'done', id: 'c2' }])
      && drops.some(d => d.includes('알 수 없는 칸')) && drops.some(d => d.includes('kind는')) && drops.some(d => d.includes('최대 2개')),
      'coop drops bad entries, unknown keys, and >2 overflow non-fatally while keeping answer and valid entries', JSON.stringify({ coop: a.coop, drops }));
  }
  {
    const a = { decision: 'hold', coop: [
      'not-object',
      { op: 'fly', id: 'c1' },
      { op: 'open', kind: 'help', what: '   ' },
      { op: 'open', kind: 'help', what: '도움', need: 0 },
      { op: 'open', kind: 'help', what: '도움', item: 'bad item' },
      { op: 'open', kind: 'help', what: '도움', count: 0 },
      { op: 'open', kind: 'help', what: '도움', to: [] },
      { op: 'propose', id: 'c1' },
      { op: 'notify', id: 'c1' },
      { op: 'notify', id: 'c1', note: '   ' },
      { op: 'notify', id: 'c1', note: '우회', to: [] },
      { op: 'accept' },
      { op: 'start', id: 'c1', to: ['Claude'] },
    ] };
    const drops = [];
    const err = shape(a, [], drops);
    ok(err === null && !('coop' in a) && drops.length === 13, 'coop all-invalid list is dropped cleanly with per-entry drop reasons', JSON.stringify(drops));
  }
  {
    const a = { decision: 'keep', coop: { op: 'open', kind: 'escort', what: '동행', need: 5 } }, drops = [];
    ok(shape(a, [], drops) === null && a.coop[0].need === 5 && drops.length === 0, 'coop open accepts dynamic positive need (>3; game board caps to online teammates)');
  }
  {
    const a = { decision: 'keep', coop: { op: 'open', kind: 'escort', what: '가'.repeat(115) } }, drops = [];
    ok(shape(a, [], drops) === null && a.coop[0].what.length === 100 && drops.length === 1 && drops[0].includes('앞 100자만'), 'coop what over 100 chars is truncated with drop note');
  }
  {
    const a = { decision: 'keep', coop: { op: 'open', kind: 'escort', what: 'a'.repeat(99) + '😀😀' } }, drops = [];
    ok(shape(a, [], drops) === null && Array.from(a.coop[0].what).length === 100 && a.coop[0].what.endsWith('😀') && drops.length === 1,
      'coop what truncation preserves surrogate pairs on 100 code-point boundary', JSON.stringify({ what: a.coop?.[0]?.what, drops }));
  }
  {
    const a = { decision: 'keep', coop: null }, drops = [];
    ok(shape(a, [], drops) === null && !('coop' in a) && drops.length === 0, 'coop: null is silently omitted');
  }
}

// The same goals are parsed by Core/AIPlanProtocol in GoalContractTests.
{
  const contract = JSON.parse(fs.readFileSync(path.join(HERE, 'fixtures/goal-contract.json'), 'utf8'));
  for (const c of contract.cases) {
    const got = shape({ decision: 'set', goal: structuredClone(c.goal) });
    ok(got === c.bridgeError, 'shared goal contract: ' + c.name, String(got));
  }
  const protocolSource = fs.readFileSync(path.join(HERE, '../protocol.mjs'), 'utf8');
  const allowed = protocolSource.match(/const GOAL_DO = (\[[^;]+\]);/)[1];
  ok(same(JSON.parse(allowed.replaceAll("'", '"')), contract.wireNames), 'bridge and C# share the exact external vocabulary');
}
// sleep / use: one goalShape for the goal and every plan step; a JSON null is a field left out; the common mode/second, max_count
// and count_is rules hold for them as for the other verbs
{
  const S = [
    [{ do: 'sleep', item: null, count: null, slot: null, where: null, keep: null, slots: null, all: null }, null],
    [{ do: 'use', item: 'HealingPotion', slot: null, count: null, where: null, keep: null, slots: null, all: null }, null],
    [{ do: 'use', item: 'HealingPotion', slot: 2147483647, count: 1 }, null],
    [{ do: 'use', item: 'HealingPotion', count: 5 }, null],
    [{ do: 'use', item: 'HealingPotion', count: 2147483647 }, null],
    [{ do: 'use', item: 'HealingPotion', count: 2147483648 }, 'use count must be positive integer'],
    [{ do: 'use', item: 'HealingPotion', count: 1.5 }, 'use count must be positive integer'],
    [{ do: 'use', item: 'HealingPotion', slot: 2147483648 }, 'use slot must be a nonnegative integer'],
    [{ do: 'use', item: null }, 'use needs item'],
    [{ do: 'use', item: '' }, 'use needs item'],
    [{ do: 'use', item: 'HealingPotion', where: '' }, 'use does not accept where/keep/slots/all'],
    [{ do: 'sleep', all: false }, 'sleep takes no arguments'],
    [{ do: 'sleep', mode: 'bed' }, 'mode/second are only for life goals'],
    [{ do: 'use', item: 'HealingPotion', second: 'x' }, 'mode/second are only for life goals'],
    [{ do: 'use', item: 'HealingPotion', mode: '' }, null],
    [{ do: 'use', item: 'HealingPotion', max_count: 1 }, 'max_count is only for an explicit gather ceiling'],
    [{ do: 'Sleep' }, 'bad goal.do'],
  ];
  const bad = [];
  for (const [goal, want] of S) {
    const one = shape({ decision: 'set', goal: structuredClone(goal) });
    const plan = shape({ decision: 'set', plan: [{ do: 'home' }, structuredClone(goal)] });
    if (one !== want || plan !== (want === null ? null : `plan[1]: ${want}`)) bad.push(`${JSON.stringify(goal)} -> ${one} / ${plan}`);
  }
  ok(!bad.length, `sleep / use shape table (${S.length} cases, single goal and plan[1]): nulls left out, the plan prefix on errors`, bad.join('; '));
  const warn = [];
  const a = { decision: 'set', plan: [{ do: 'home' }, { do: 'sleep', count_is: 'total' }, { do: 'use', item: 'HealingPotion', count_is: 'more' }] };
  ok(shape(a, warn) === null && !('count_is' in a.plan[1]) && !('count_is' in a.plan[2]) && warn.length === 2 && warn[0].at === 'plan[1]' && warn[1].at === 'plan[2]',
    'sleep / use: count_is is removed and named (not a refusal)', JSON.stringify(warn));
  const m = { decision: 'set', goal: { do: 'use', item: 'HealingPotion', mode: null } };
  ok(shape(m) === null && !('mode' in m.goal), 'use: a null mode is removed as for the other verbs');
}
// look / sort_chest: a where of one of the four forms and nothing else, for the goal and every plan step
{
  const need = (d) => `${d} needs where: chest:x,y, chest:<ID>@x,y, area:x,y,size or base:area:x,y,size`;
  const S = [
    [{ do: 'look', where: 'chest:118,-42' }, null],
    [{ do: 'look', where: 'chest:Chest@-3,0' }, null],
    [{ do: 'look', where: 'area:96,-64,32' }, null],
    [{ do: 'look', where: 'base:area:-32,0,16' }, null],
    [{ do: 'sort_chest', where: 'chest:3,5', item: null, count: null, slot: null, keep: null, slots: null, all: null, mode: null, second: null }, null],
    [{ do: 'sort_chest', where: 'area:0,0,999999999' }, null],
    [{ do: 'look' }, need('look')],
    [{ do: 'look', where: null }, need('look')],
    [{ do: 'look', where: '' }, need('look')],
    [{ do: 'look', where: 'chest:3' }, need('look')],
    [{ do: 'look', where: 'chest:+3,5' }, need('look')],
    [{ do: 'look', where: 'chest:-0,5' }, need('look')],
    [{ do: 'look', where: 'chest:3,5 ' }, need('look')],
    [{ do: 'look', where: 'chest:@3,5' }, need('look')],
    [{ do: 'look', where: 'chest:1234567890,5' }, need('look')],
    [{ do: 'look', where: 'area:1,2' }, need('look')],
    [{ do: 'look', where: 'area:1,2,-4' }, need('look')],
    [{ do: 'look', where: 'base:main' }, need('look')],
    [{ do: 'look', where: 'base:chest:3,5' }, need('look')],
    [{ do: 'sort_chest', where: 'station:Furnace@1,2' }, need('sort_chest')],
    [{ do: 'sort_chest', where: ['chest:3,5'] }, need('sort_chest')],
    [{ do: 'look', where: 'chest:3,5', item: 'Wood' }, 'look takes where only'],
    [{ do: 'look', where: 'chest:3,5', count: 1 }, 'look takes where only'],
    [{ do: 'look', where: 'chest:3,5', keep: 0 }, 'look takes where only'],
    [{ do: 'sort_chest', where: 'chest:3,5', slot: 0 }, 'sort_chest takes where only'],
    [{ do: 'sort_chest', where: 'chest:3,5', slots: [1] }, 'sort_chest takes where only'],
    [{ do: 'sort_chest', where: 'chest:3,5', all: true }, 'sort_chest takes where only'],
    [{ do: 'sort_chest', where: 'chest:3,5', second: 'x' }, 'sort_chest takes where only'],
    [{ do: 'look', where: 'chest:3,5', max_count: 1 }, 'max_count is only for an explicit gather ceiling'],
    [{ do: 'Look', where: 'chest:3,5' }, 'bad goal.do'],
    [{ do: 'sort', where: 'chest:3,5' }, 'bad goal.do'],
  ];
  const bad = [];
  for (const [goal, want] of S) {
    const one = shape({ decision: 'set', goal: structuredClone(goal) });
    const plan = shape({ decision: 'set', plan: [{ do: 'home' }, structuredClone(goal)] });
    if (one !== want || plan !== (want === null ? null : `plan[1]: ${want}`)) bad.push(`${JSON.stringify(goal)} -> ${one} / ${plan}`);
  }
  ok(!bad.length, `look / sort_chest shape table (${S.length} cases, single goal and plan[1]): the four where forms, no other field`, bad.join('; '));
  const warn = [];
  const a = { decision: 'set', plan: [{ do: 'look', where: 'chest:3,5', count_is: 'total' }, { do: 'sort_chest', where: 'chest:3,5' }] };
  ok(shape(a, warn) === null && !('count_is' in a.plan[0]) && warn.length === 1 && warn[0].at === 'plan[0]', 'look: count_is is removed and named (not a refusal)', JSON.stringify(warn));
}
// look / sort_chest: the keys they may carry — the one table the mod reads too (ChestPointTests CP2 reads the same file with
// Core/AIPlanProtocol + AIChestPointRules.Form). A key outside it is refused unless its value is a JSON null: the text 'null', '',
// a wrong type and an unknown key alike, as the single goal and as a plan step; count_is is dropped and named, never a refusal
{
  const table = JSON.parse(fs.readFileSync(path.join(HERE, 'fixtures/chest-point-shape.json'), 'utf8'));
  const bad = [];
  for (const c of table.cases) {
    const one = shape({ decision: 'set', goal: structuredClone(c.goal) });
    const plan = shape({ decision: 'set', plan: [{ do: 'home' }, structuredClone(c.goal)] });
    if ((one === null) !== c.taken || (plan === null) !== c.taken) bad.push(`${c.name}: ${JSON.stringify(c.goal)} -> ${one} / ${plan}`);
  }
  ok(!bad.length && table.cases.some(c => c.taken) && table.cases.some(c => !c.taken), `look / sort_chest shared key table (${table.cases.length} cases, single goal and plan[1])`, bad.join('; '));
  const protocolSource = fs.readFileSync(path.join(HERE, '../protocol.mjs'), 'utf8');
  const allowed = protocolSource.match(/const CHEST_POINT_KEYS = (\[[^;]+\]);/)[1];
  ok(same(JSON.parse(allowed.replaceAll("'", '"')), table.allowedKeys), 'look / sort_chest: the bridge allows exactly the shared table\'s keys');
  for (const [extra, what] of [[{ mode: 'null' }, 'mode "null"'], [{ second: 'null' }, 'second "null"'], [{ mode: '' }, 'mode ""'], [{ note: 'x' }, 'an unknown key'], [{ priority: 0 }, 'an unknown key 0']]) {
    const g = { do: 'look', where: 'chest:3,5', ...extra };
    ok(shape({ decision: 'set', goal: structuredClone(g) }) === 'look takes where only' && shape({ decision: 'set', plan: [{ do: 'home' }, structuredClone(g)] }) === 'plan[1]: look takes where only',
      `look with ${what}: refused with its own words, goal and plan step`);
  }
  const warn = [];
  const g = { decision: 'set', goal: { do: 'sort_chest', where: 'chest:3,5', count_is: 'more', note: null } };
  ok(shape(g, warn) === null && !('count_is' in g.goal) && warn.length === 1 && warn[0].at === 'goal', 'sort_chest: count_is is the one key dropped and named instead of refused; a JSON null key is left as no field', JSON.stringify(warn));
}
// hunt: item / where optional (at least one required), where boss:<ObjectID>@x,y or tile:x,y, no count/keep/slot/mode/second/max_count
{
  const H = [
    [{ do: 'hunt', item: 'SlimeBoss', where: 'boss:SlimeBoss@120,-45' }, null],
    [{ do: 'hunt', item: ' SlimeBoss ', where: ' boss:SlimeBoss@120,-45 ' }, null],
    [{ do: 'hunt', item: 'SlimeBoss' }, null],
    [{ do: 'hunt', item: 'BossLarva', where: 'boss:BossLarva@200,0' }, null],
    [{ do: 'hunt', item: 'BossLarva' }, null],
    [{ do: 'hunt', where: 'boss:BossLarva@-180,85' }, null],
    [{ do: 'hunt', item: 'BossLarva', where: 'tile:200,0' }, null],
    [{ do: 'hunt', where: 'boss:LarvaHiveBoss@-10,25' }, null],
    [{ do: 'hunt', where: 'tile:40,-80' }, null],
    [{ do: 'hunt', item: 'ShamanBoss', where: 'tile:40,-80' }, null],
    [{ do: 'hunt', item: '   ', where: 'tile:40,-80' }, null],
    [{ do: 'hunt', item: 'SlimeBoss', where: '   ' }, null],
    [{ do: 'hunt', item: 'SlimeBoss', where: null, count: null, keep: null, slot: null, slots: null, all: null }, null],
    [{ do: 'hunt' }, 'hunt needs item or where'],
    [{ do: 'hunt', item: '', where: '' }, 'hunt needs item or where'],
    [{ do: 'hunt', item: '   ', where: '   ' }, 'hunt needs item or where'],
    [{ do: 'hunt', item: null, where: null }, 'hunt needs item or where'],
    [{ do: 'hunt', item: 5 }, 'hunt item must be a string'],
    [{ do: 'hunt', where: 5 }, 'hunt where must be a string'],
    [{ do: 'hunt', item: '3Bad' }, 'hunt item must be a valid ObjectID name'],
    [{ do: 'hunt', where: 'base' }, 'hunt where must be boss:<ObjectID>@x,y or tile:x,y'],
    [{ do: 'hunt', where: 'ore:CopperOre@1,2' }, 'hunt where must be boss:<ObjectID>@x,y or tile:x,y'],
    [{ do: 'hunt', where: 'boss:SlimeBoss' }, 'hunt where must be boss:<ObjectID>@x,y or tile:x,y'],
    [{ do: 'hunt', where: 'boss:SlimeBoss@@1,2' }, 'hunt where must be boss:<ObjectID>@x,y or tile:x,y'],
    [{ do: 'hunt', where: 'tile:1,2,3' }, 'hunt where must be boss:<ObjectID>@x,y or tile:x,y'],
    [{ do: 'hunt', item: 'SlimeBoss', where: 'boss:ShamanBoss@1,2' }, 'hunt item and where boss mismatch'],
    [{ do: 'hunt', item: 'BossLarva', where: 'boss:SlimeBoss@1,2' }, 'hunt item and where boss mismatch'],
    [{ do: 'hunt', item: 'SlimeBoss', count: 1 }, 'hunt does not accept count/keep/slot/slots/all'],
    [{ do: 'hunt', item: 'SlimeBoss', count: -3 }, 'hunt does not accept count/keep/slot/slots/all'],
    [{ do: 'hunt', item: 'SlimeBoss', count: 0 }, 'hunt does not accept count/keep/slot/slots/all'],
    [{ do: 'hunt', item: 'SlimeBoss', count: 1.5 }, 'hunt does not accept count/keep/slot/slots/all'],
    [{ do: 'hunt', item: 'SlimeBoss', keep: 0 }, 'hunt does not accept count/keep/slot/slots/all'],
    [{ do: 'hunt', item: 'SlimeBoss', slot: 0 }, 'hunt does not accept count/keep/slot/slots/all'],
    [{ do: 'hunt', item: 'SlimeBoss', all: false }, 'hunt does not accept count/keep/slot/slots/all'],
    [{ do: 'hunt', item: 'SlimeBoss', slots: [1] }, 'hunt does not accept count/keep/slot/slots/all'],
    [{ do: 'hunt', item: 'SlimeBoss', mode: 'melee' }, 'mode/second are only for life goals'],
    [{ do: 'hunt', item: 'SlimeBoss', second: 'x' }, 'mode/second are only for life goals'],
    [{ do: 'hunt', item: 'SlimeBoss', max_count: 1 }, 'max_count is only for an explicit gather ceiling'],
  ];
  const bad = [];
  for (const [goal, want] of H) {
    const one = shape({ decision: 'set', goal: structuredClone(goal) });
    const plan = shape({ decision: 'set', plan: [{ do: 'home' }, structuredClone(goal)] });
    if (one !== want || plan !== (want === null ? null : `plan[1]: ${want}`)) bad.push(`${JSON.stringify(goal)} -> ${one} / ${plan}`);
  }
  ok(!bad.length, `hunt shape table (${H.length} cases, single goal and plan[1])`, bad.join('; '));
  const warn = [];
  const a = { decision: 'set', goal: { do: 'hunt', item: 'SlimeBoss', count_is: 'total' } };
  ok(shape(a, warn) === null && !('count_is' in a.goal) && warn.length === 1 && warn[0].do === 'hunt',
    'hunt: count_is is removed and named in warn', JSON.stringify(warn));
}
// 목표 수 규칙 S7 (2026-11-12): count_is is total / more on a gather / craft step only; anything else is removed from that step and
// named in the warn list (plan.mjs logs it as count_is_dropped); the answer is never refused for it, a JSON null is no field
{
  const warn = [];
  const a = { decision: 'set', plan: [{ do: 'gather', item: 'Wood', count: 15, count_is: ' Total ' }, { do: 'craft', item: 'WoodHelm', count: 1, count_is: 'more' }, { do: 'smelt', mode: 'put', item: 'CopperBar', count: 2, count_is: 'total' }, { do: 'gather', item: 'Wood', count: 3, count_is: 'all' }, { do: 'gather', item: 'Wood', count: 3, count_is: null }] };
  ok(shape(a, warn) === null && a.plan[0].count_is === 'total' && a.plan[1].count_is === 'more' && !('count_is' in a.plan[2]) && !('count_is' in a.plan[3]) && !('count_is' in a.plan[4]), 'S7: count_is kept on gather / craft (normalized), removed elsewhere or when unknown; the answer is taken');
  ok(JSON.stringify(warn) === JSON.stringify([{ at: 'plan[2]', do: 'smelt', value: 'total' }, { at: 'plan[3]', do: 'gather', value: 'all' }]), 'S7: the removed values are named for the log (a null is not)', JSON.stringify(warn));
  const g = { decision: 'set', goal: { do: 'take', item: 'Wood', count: 1, count_is: 'more' } }; const w2 = [];
  ok(shape(g, w2) === null && !('count_is' in g.goal) && w2.length === 1 && w2[0].at === 'goal', 'S7: the one goal too; shape() without a warn list works as before');
  ok(shape({ decision: 'set', goal: { do: 'gather', item: 'Wood', count: 5, count_is: 7 } }) === null, 'S7: a non-string count_is is removed, not an error');
  // unusedfix-8c (사용자 결정 2026-11-20): a maintain where that is no station word ("legs": the equipment slot) is taken as left out and logged;
  // a valid station unchanged; a malformed station word still refused
  { const w = []; const m = { decision: 'set', plan: [{ do: 'maintain', mode: 'repair', item: 'WoodPantsArmor', where: 'legs' }, { do: 'maintain', mode: 'repair', item: 'WoodSword', where: 'station:SalvageAndRepairStation@-80,33' }] };
    ok(shape(m, w) === null && !('where' in m.plan[0]) && m.plan[1].where === 'station:SalvageAndRepairStation@-80,33' && JSON.stringify(w) === JSON.stringify([{ at: 'plan[0]', do: 'maintain', field: 'where', value: 'legs' }]),
      `M8c maintain where "legs": left out (the answer accepted), logged; a valid station where unchanged (${JSON.stringify(w)})`);
    const g8 = { decision: 'set', goal: { do: 'maintain', mode: 'repair', item: 'WoodSword', where: 'station:SalvageAndRepairStation' } };
    ok(shape(g8, []) === null && g8.goal.where === 'station:SalvageAndRepairStation', 'M8c maintain where station:<ObjectID> (bare) unchanged');
    const bad1 = shape({ decision: 'set', goal: { do: 'maintain', mode: 'repair', item: 'WoodSword', where: 'station:SalvageAndRepairStation@x,33' } }, []);
    const bad2 = shape({ decision: 'set', goal: { do: 'maintain', mode: 'repair', item: 'WoodSword', where: 'station:' } }, []);
    ok(typeof bad1 === 'string' && bad1.startsWith('maintain where must be station:') && typeof bad2 === 'string' && bad2.startsWith('maintain where must be station:'), `M8c a malformed station word is still refused (${bad1} | ${bad2})`);
    const sm = shape({ decision: 'set', goal: { do: 'smelt', mode: 'take', item: 'CopperBar', where: 'legs' } }, []);
    ok(typeof sm === 'string' && sm.startsWith('smelt where must be'), 'M8c only maintain is tolerant: a smelt where "legs" is still refused');
    const ps0 = fs.readFileSync(path.join(HERE, '../plan.mjs'), 'utf8');
    ok(ps0.includes("maintain_where_dropped: countIsDropped.some((x) => x.field === 'where')") && ps0.includes('count_is_dropped: countIsDropped.some((x) => !x.field)'), 'M8c plan.jsonl: the dropped where logged apart (maintain_where_dropped), count_is_dropped as before'); }
  const planSrc = fs.readFileSync(path.join(HERE, '../plan.mjs'), 'utf8');
  ok(planSrc.includes('shape(answer, countIsDropped, shapeDrops)') && planSrc.includes('dropsText(shapeDrops)') && planSrc.includes('count_is_dropped: countIsDropped.some((x) => !x.field)'), 'R1: plan.mjs logs the removed count_is values (count_is_dropped)');
}
console.log('cliErr()');
{
  const maintenance = JSON.parse(fs.readFileSync(path.join(HERE, 'fixtures/maintenance-contract.json'), 'utf8'));
  for (const row of maintenance.cases) {
    const ansGoal = { decision: 'set', goal: structuredClone(row.goal) };
    const ansPlan = { decision: 'set', plan: [structuredClone(row.goal)] };
    const gotGoal = shape(ansGoal, []);
    const gotPlan = shape(ansPlan, []);
    // unusedfix-8c: bridgeDrop — the bridge takes a where that is no station word as left out (the mod's own form still refuses it: valid false)
    if (row.bridgeDrop) {
      ok(gotGoal === null && !('where' in ansGoal.goal) && gotPlan === null && !('where' in ansPlan.plan[0]),
        'shared maintenance selector (bridge drops the where, goal & plan[]): ' + row.name, `${gotGoal} | ${gotPlan}`);
    } else {
      ok((gotGoal === null) === row.valid && (gotPlan === null) === row.valid,
        'shared maintenance selector (goal & plan[]): ' + row.name, `${gotGoal} | ${gotPlan}`);
    }
  }
  // equip's gear set: the same cases as core-tests (InventoryGoalTests)
  for (const row of JSON.parse(fs.readFileSync(path.join(HERE, 'fixtures/equip-set-contract.json'), 'utf8')).cases) {
    const gotGoal = shape({ decision: 'set', goal: structuredClone(row.goal) }), gotPlan = shape({ decision: 'set', plan: [structuredClone(row.goal)] });
    ok((gotGoal === null) === row.valid && (gotPlan === null) === row.valid, 'shared equip set (goal & plan[]): ' + row.name, `${gotGoal} | ${gotPlan}`);
  }
  const normNull = { decision: 'set', goal: { do: 'maintain', mode: 'repair', slots: null, all: null } };
  const normFalse = { decision: 'set', plan: [{ do: 'maintain', mode: 'repair', slots: [4, 51], all: false }] };
  ok(shape(normNull) === null && !('slots' in normNull.goal) && !('all' in normNull.goal)
    && shape(normFalse) === null && !('all' in normFalse.plan[0]) && same(normFalse.plan[0].slots, [4, 51]),
    'maintain repair normalizes slots:null / all:null / all:false away on goal and plan[]');
  const slotsItemErr = shape({ decision: 'set', goal: { do: 'maintain', mode: 'repair', slots: [4], item: 'CopperMiningPick' } });
  const slotsItemPlanErr = shape({ decision: 'set', plan: [{ do: 'maintain', mode: 'repair', slots: [4], item: 'CopperMiningPick' }] });
  ok(slotsItemErr === 'maintain repair에서 slots와 item은 함께 쓸 수 없음 — slots 또는 item 중 하나만 남기세요'
    && slotsItemPlanErr === 'plan[0]: maintain repair에서 slots와 item은 함께 쓸 수 없음 — slots 또는 item 중 하나만 남기세요',
    'maintain repair slots+item returns exact Korean exclusion message', `${slotsItemErr} | ${slotsItemPlanErr}`);
  const s64 = Array.from({ length: 64 }, (_, i) => i);
  const s65 = Array.from({ length: 65 }, (_, i) => i);
  ok(shape({ decision: 'set', goal: { do: 'maintain', mode: 'repair', slots: s64 } }) === null
    && shape({ decision: 'set', goal: { do: 'maintain', mode: 'repair', slots: s65 } }) !== null,
    'maintain repair slots length cap is 64 (64 accepted, 65 refused)');

  // maintain reinforce: one item in its slot, or slots, or all:true (an item beside it)
  for (const wrap of [(g) => ({ decision: 'set', goal: g }), (g) => ({ decision: 'set', plan: [{ do: 'home' }, g] })]) {
    for (const good of [{ slot: 3 }, { slot: 0, count: 1 }, { slot: 3, where: 'station:SalvageAndRepairStation@-1,-2' }, { all: true }, { item: null, all: true }, { item: null, slots: [3] }]) {
      const e = shape(wrap({ do: 'maintain', mode: 'reinforce', item: 'CopperSword', ...good }));
      ok(e === null, 'maintain reinforce accepted: ' + JSON.stringify(good), e);
    }
    for (const bad of [{ item: 'CopperSword' }, { slot: 3 }, { item: 'null', slot: 3 }, { item: 'CopperSword', slots: [3] }, { slots: [3], all: true }, { all: true, count: 1 }, { all: false }, { item: 'CopperSword', slot: 3, all: true },
      { item: 'CopperSword', slot: 3, slots: [3] }, { item: 'CopperSword', slot: 3, from: 'unused' }, { item: 'CopperSword', slot: 3, count: 2 }])
      ok(shape(wrap({ do: 'maintain', mode: 'reinforce', ...bad })) !== null, 'maintain reinforce refused: ' + JSON.stringify(bad));
  }
  ok(shape({ decision: 'set', goal: { do: 'maintain', mode: 'reinforce', item: 'CopperSword' } }) === 'maintain reinforce needs both item and slot, or slots, or all:true'
    && shape({ decision: 'set', goal: { do: 'maintain', mode: 'strengthen' } }) === 'maintain mode must be repair/reinforce/upgrade/recover/salvage', 'maintain reinforce says what is missing');

  // maintain salvage batch forms: (1) single item+slot, (2) bag slots:[...], (3) [안 씀] from:"unused" + optional item/count,
  // plus mutual exclusions and rejection of `from` on all non-salvage maintain modes and every other verb.
  const salvageOk = [
    { do: 'maintain', mode: 'salvage', item: 'CopperMiningPick', slot: 12 },
    { do: 'maintain', mode: 'salvage', item: 'CopperMiningPick', slot: 0, count: 1, from: null, slots: null, all: null },
    { do: 'maintain', mode: 'salvage', slots: [10, 11, 12] },
    { do: 'maintain', mode: 'salvage', slots: [0], where: 'station:SalvageAndRepairStation@-1,-2' },
    { do: 'maintain', mode: 'salvage', slots: s64 },
    { do: 'maintain', mode: 'salvage', slots: [10, 11], item: null, slot: null, from: null, all: null },
    { do: 'maintain', mode: 'salvage', from: 'unused' },
    { do: 'maintain', mode: 'salvage', from: 'unused', item: 'CopperSword' },
    { do: 'maintain', mode: 'salvage', from: 'unused', count: 1 },
    { do: 'maintain', mode: 'salvage', from: 'unused', count: 5, where: 'station:SalvageAndRepairStation' },
    { do: 'maintain', mode: 'salvage', from: 'unused', item: 'CopperSword', count: 2147483647, where: 'station:SalvageAndRepairStation@-1,-2' },
    { do: 'maintain', mode: 'salvage', from: 'unused', item: null, slot: null, slots: null, all: null },
    { do: 'maintain', mode: 'salvage', from: 'unused', item: '' },
    { do: 'maintain', mode: 'salvage', from: 'unused', item: 'null' },
  ];
  const salvageBad = [
    { do: 'maintain', mode: 'salvage', slots: [] },
    { do: 'maintain', mode: 'salvage', slots: s65 },
    { do: 'maintain', mode: 'salvage', slots: [4, 4] },
    { do: 'maintain', mode: 'salvage', slots: [-1] },
    { do: 'maintain', mode: 'salvage', slots: [1.5] },
    { do: 'maintain', mode: 'salvage', slots: ['4'] },
    { do: 'maintain', mode: 'salvage', slots: '4,5' },
    { do: 'maintain', mode: 'salvage', slots: [10], slot: 10 },
    { do: 'maintain', mode: 'salvage', slots: [10], item: 'CopperSword' },
    { do: 'maintain', mode: 'salvage', slots: [10], count: 1 },
    { do: 'maintain', mode: 'salvage', slots: [10], count: 2 },
    { do: 'maintain', mode: 'salvage', slots: [10], all: true },
    { do: 'maintain', mode: 'salvage', slots: [10], all: false },
    { do: 'maintain', mode: 'salvage', slots: [10], from: 'unused' },
    { do: 'maintain', mode: 'salvage', from: 'unused', slot: 10 },
    { do: 'maintain', mode: 'salvage', from: 'unused', all: true },
    { do: 'maintain', mode: 'salvage', from: 'unused', all: false },
    { do: 'maintain', mode: 'salvage', from: 'unused', count: 0 },
    { do: 'maintain', mode: 'salvage', from: 'unused', count: -1 },
    { do: 'maintain', mode: 'salvage', from: 'unused', count: 1.5 },
    { do: 'maintain', mode: 'salvage', from: 'unused', count: '3' },
    { do: 'maintain', mode: 'salvage', from: 'unused', count: null },
    { do: 'maintain', mode: 'salvage', from: 'unused', count: 2147483648 },
    { do: 'maintain', mode: 'salvage', from: '' },
    { do: 'maintain', mode: 'salvage', from: 'null' },
    { do: 'maintain', mode: 'salvage', from: 'bag' },
    { do: 'maintain', mode: 'salvage', from: 'UNUSED' },
    { do: 'maintain', mode: 'salvage', from: ' unused ' },
    { do: 'maintain', mode: 'salvage', from: 1 },
    { do: 'maintain', mode: 'salvage', from: true },
    { do: 'maintain', mode: 'salvage', from: ['unused'] },
    { do: 'maintain', mode: 'repair', from: 'unused' },
    { do: 'maintain', mode: 'upgrade', item: 'CopperSword', slot: 1, from: 'unused' },
    { do: 'maintain', mode: 'recover', from: 'unused' },
    { do: 'maintain', mode: 'repair', count: 2 },
    { do: 'maintain', mode: 'salvage', item: 'CopperSword', slot: 1, count: 2 },
  ];
  const badSalvageCases = [];
  for (const g of salvageOk) {
    const e1 = shape({ decision: 'set', goal: structuredClone(g) });
    const e2 = shape({ decision: 'set', plan: [structuredClone(g)] });
    if (e1 !== null || e2 !== null) badSalvageCases.push(`OK failed: ${JSON.stringify(g)} -> ${e1} / ${e2}`);
  }
  for (const g of salvageBad) {
    const e1 = shape({ decision: 'set', goal: structuredClone(g) });
    const e2 = shape({ decision: 'set', plan: [structuredClone(g)] });
    if (e1 === null || e2 === null) badSalvageCases.push(`BAD accepted: ${JSON.stringify(g)} -> ${e1} / ${e2}`);
  }
  ok(!badSalvageCases.length, `maintain salvage 3 forms, exclusions, count, and from validation (${salvageOk.length} ok + ${salvageBad.length} bad, goal & plan[])`, badSalvageCases.join('; '));

  const unusedNorm = { decision: 'set', goal: { do: 'maintain', mode: 'salvage', from: 'unused', item: 'null', slot: null, slots: null, all: null } };
  ok(shape(unusedNorm) === null && unusedNorm.goal.from === 'unused' && !('item' in unusedNorm.goal) && !('slots' in unusedNorm.goal) && !('all' in unusedNorm.goal),
    'maintain salvage from:"unused" strips empty/null item and null optional fields');

  // Every non-maintain verb must reject non-null `from` (and treat `from: null` as omitted).
  const nonMaintainFromVerbs = [
    { do: 'sleep' },
    { do: 'use', item: 'HealingPotion' },
    { do: 'hunt', item: 'SlimeBoss' },
    { do: 'look', where: 'chest:3,5' },
    { do: 'sort_chest', where: 'chest:3,5' },
    { do: 'gather', item: 'Wood', count: 5 },
    { do: 'craft', item: 'Torch', count: 1 },
    { do: 'store', item: 'Wood' },
    { do: 'take', item: 'Wood', count: 1 },
    { do: 'farm', mode: 'hoe' },
    { do: 'cook', mode: 'take' },
    { do: 'smelt', mode: 'take' },
    { do: 'goto', where: 'base' },
    { do: 'place', item: 'Torch' },
    { do: 'explore' },
    { do: 'follow' },
    { do: 'home' },
    { do: 'equip', item: 'WoodHelm' },
    { do: 'unequip', item: 'WoodHelm' },
    { do: 'hold', item: 'WoodSword' },
    { do: 'drop', item: 'Wood' },
    { do: 'give', item: 'Wood', where: 'Host' },
    { do: 'recover_grave' },
  ];
  const badFromLeak = [];
  for (const g of nonMaintainFromVerbs) {
    for (const v of ['unused', '', 0, false]) {
      const e1 = shape({ decision: 'set', goal: { ...g, from: v } });
      const e2 = shape({ decision: 'set', plan: [{ ...g, from: v }] });
      if (e1 === null || e2 === null) badFromLeak.push(`${g.do} from=${JSON.stringify(v)} -> ${e1}/${e2}`);
    }
    const aNull = { decision: 'set', goal: { ...g, from: null } };
    const eNull = shape(aNull);
    if (eNull !== null || 'from' in aNull.goal) badFromLeak.push(`${g.do} from=null -> ${eNull}, hasFrom=${'from' in aNull.goal}`);
  }
  ok(!badFromLeak.length, `non-maintain verbs reject non-null from and strip from:null (${nonMaintainFromVerbs.length} verbs)`, badFromLeak.join('; '));
}
{
  const contract = JSON.parse(fs.readFileSync(path.join(HERE, 'fixtures/life-contract.json'), 'utf8'));
  for (const row of contract.cases) {
    const answer = { decision: 'set', goal: structuredClone(row.goal) };
    const got = shape(answer);
    ok((got === null) === row.bridgeValid, 'shared life selector: ' + row.name, String(got));
  }
  for (const count of [-1, 0, 2147483648, 2.5, '6']) ok(shape({ decision: 'set', goal: { do: 'farm', mode: 'plant', count } }) !== null, 'farm invalid count type/range: ' + count);
  ok(shape({ decision: 'set', goal: { do: 'cook', mode: 3 } }) !== null && shape({ decision: 'set', goal: { do: 'cook', mode: 'put', second: 3 } }) !== null, 'selector strings require string types');
  // 2026-11-08 자동 가공: smelt put / take
  const sm = (goal) => shape({ decision: 'set', goal });
  ok(sm({ do: 'smelt', mode: 'put', item: 'CopperBar', count: 5, where: 'station:Furnace@3,0' }) === null, 'smelt put with item, count, station where');
  ok(sm({ do: 'smelt', mode: 'put', item: 'CopperBar', count: 5 }) === null, 'smelt put without where (nearest suitable station)');
  ok(sm({ do: 'smelt', mode: 'take', where: 'station:Furnace@3,0' }) === null && sm({ do: 'smelt', mode: 'take', item: 'CopperBar', count: 2 }) === null, 'smelt take: item / count / where optional');
  ok(shape({ decision: 'set', plan: [{ do: 'smelt', mode: 'put', item: 'CopperBar', count: 20, where: 'station:Furnace@3,0' }, { do: 'gather', item: 'Wood', count: 20 }, { do: 'smelt', mode: 'take', item: 'CopperBar', where: 'station:Furnace@3,0' }] }) === null, 'a plan put -> other step -> take');
  ok(sm({ do: 'smelt' }) !== null && sm({ do: 'smelt', mode: 'wait' }) !== null, 'smelt needs mode put/take');
  ok(sm({ do: 'smelt', mode: 'put', item: 'CopperBar' }) !== null && sm({ do: 'smelt', mode: 'put', count: 3 }) !== null, 'smelt put needs item and count');
  for (const count of [0, -1, 2.5, '3', 2147483648]) ok(sm({ do: 'smelt', mode: 'take', count }) !== null, 'smelt invalid count: ' + count);
  ok(sm({ do: 'smelt', mode: 'take', where: 'pot:CookingPot@1,1' }) !== null && sm({ do: 'smelt', mode: 'take', where: 'base' }) !== null, 'smelt where is a station');
  ok(sm({ do: 'smelt', mode: 'put', item: 'CopperBar', count: 1, second: 'TinOre' }) !== null && sm({ do: 'smelt', mode: 'take', slot: 3 }) !== null, 'smelt refuses second / slot');
  // 채굴 탐험 모드: explore accepts mode omitted / null / "" / "null" / "dig" and refuses other modes, non-string mode, or second (both goal and plan[])
  const exOk = [
    { do: 'explore' },
    { do: 'explore', mode: null },
    { do: 'explore', mode: '' },
    { do: 'explore', mode: 'null' },
    { do: 'explore', second: null },
    { do: 'explore', second: '' },
    { do: 'explore', second: 'null' },
    { do: 'explore', mode: 'dig' },
    { do: 'explore', mode: 'dig', second: 'null' },
  ];
  const exBad = [
    [{ do: 'explore', mode: 'fast' }, 'explore mode must be dig'],
    [{ do: 'explore', second: 'x' }, 'explore does not accept second'],
    [{ do: 'explore', mode: 'dig', second: 'x' }, 'explore does not accept second'],
    [{ do: 'explore', mode: 3 }, 'mode must be a string'],
    [{ do: 'explore', mode: true }, 'mode must be a string'],
  ];
  for (const g of exOk) {
    const a1 = { decision: 'set', goal: structuredClone(g) };
    const a2 = { decision: 'set', plan: [structuredClone(g)] };
    const e1 = shape(a1), e2 = shape(a2);
    const wantMode = g.mode === 'dig' ? 'dig' : undefined;
    ok(e1 === null && e2 === null && a1.goal.mode === wantMode && a2.plan[0].mode === wantMode && !('second' in a1.goal) && !('second' in a2.plan[0]),
      'explore accepted (goal & plan[]): ' + JSON.stringify(g), `${e1} | ${e2}`);
  }
  for (const [g, want] of exBad) {
    const e1 = shape({ decision: 'set', goal: structuredClone(g) });
    const e2 = shape({ decision: 'set', plan: [structuredClone(g)] });
    ok(e1 === want && e2 === `plan[0]: ${want}`, 'explore refused (goal & plan[]): ' + JSON.stringify(g), `${e1} | ${e2}`);
  }
}
{ // an explore's angle goes to the mod as its where; a wrong one is taken out with a warning and the goal stays
  const of = (g) => { const a = { decision: 'set', goal: structuredClone(g) }, b = { decision: 'set', plan: [{ do: 'home' }, structuredClone(g)] }, w = [], w2 = []; return { bad: [shape(a, w), shape(b, w2)], goal: a.goal, step: b.plan[1], w, w2 }; };
  for (const [angle, where] of [[0, 'angle:0'], [359, 'angle:359'], [null, undefined], [360, undefined], ['90', undefined], [90.5, undefined], [-1, undefined]]) {
    const r = of({ do: 'explore', angle }), warned = angle !== null && where === undefined;
    ok(same(r.bad, [null, null]) && r.goal.where === where && r.step.where === where && !('angle' in r.goal) && !('angle' in r.step)
      && same(r.w, warned ? [{ at: 'goal', do: 'explore', field: 'angle', value: angle }] : []) && same(r.w2, warned ? [{ at: 'plan[1]', do: 'explore', field: 'angle', value: angle }] : []),
      `explore angle ${JSON.stringify(angle)} (goal & plan[]): where ${where}${warned ? ', warned' : ''}`, JSON.stringify(r));
  }
  const others = [{ do: 'home', angle: 90 }, { do: 'look', where: 'chest:1,2', angle: 90 }].map(of);
  ok(others.every((r) => same(r.bad, [null, null]) && !('angle' in r.goal) && !r.w.length) && !others[0].goal.where && others[1].goal.where === 'chest:1,2', 'an angle on another goal is taken out', JSON.stringify(others));
}
const CLIERR = [
  ['', 'spawn'], ['spawn ENOENT', 'spawn'], ['timeout after 90 s', 'timeout'], ['Timeout', 'spawn'], ['not logged in', 'login'],
  ['You hit your usage limit', 'limit'], ['rate_limit_error', 'limit'], ['Rate-limit', 'limit'], ['HTTP 429', 'limit'], ['402 Payment', 'limit'], ['quota exhausted', 'limit'],
  ['Limit reached', 'limit'], ['quota exceeded', 'limit'], ['you hit your limit', 'limit'], ['x4290', 'spawn'], ['timeout; not logged in', 'timeout'],
];
const cliBad = CLIERR.filter(([d, want]) => cliErr(d) !== want);
ok(!cliBad.length, `cliErr() table (${CLIERR.length} cases)`, cliBad.map(([d, w]) => `"${d}": ${cliErr(d)} != ${w}`).join('; '));

console.log('200 envelope');
const loopOk = { calls: [{ ms: 20, ok: true, chars: 900 }, { ms: 20, ok: true, chars: 1200 }], searches: 1, rounds: [{ log: [{ q: 'about', target: 'o:3050', hits: 2 }] }] };
const rOk = { ok: true, text: '{"decision":"hold"}', model: 'm', effort: 'low', detail: '', usage: { input: 10 } };
const base = { member: 'claude', cli: 'claude', r: rOk, totalMs: 1234, body: { report_id: 7, goal_rev: 3 }, loop: loopOk, brief: 'b'.repeat(100), lastTurnChars: 1200, usage: { input: 20 }, pfUsed: { queries: [] } };
const eOk = envelope({ ...base, error: null, answer: { decision: 'hold' }, bad: null });
ok(same(keys(eOk), ENVELOPE_KEYS), 'success: keys and order as bridge.mjs:280-288', keys(eOk).join(','));
ok(same(eOk, { ok: true, member: 'claude', cli: 'claude', model: 'm', effort: 'low', ms: 1234, report_id: 7, goal_rev: 3, answer: { decision: 'hold' }, raw: '{"decision":"hold"}', error: null, detail: null,
  prompt_chars: 1300, turn_chars: 1200, answer_chars: 19, usage: { input: 20 }, usage_last: { input: 10 }, stderr_api_override: false, calls: 2, searches: 1, prefetch_used: true,
  recall_summary: '미리 찾음 씀; about o:3050(2)' }), 'success: values');
const txt = JSON.stringify(eOk);
ok(txt.indexOf('"answer":') < txt.indexOf('"error":') && txt.indexOf('"error":') < txt.indexOf('"recall_summary":') && txt.endsWith(`"recall_summary":"${eOk.recall_summary}"}`), 'serialized: answer, then error, recall_summary last');
const eNote = envelope({ ...base, error: null, answer: { decision: 'hold' }, bad: null, memdbNote: '[기억] Claude: 기억 DB 읽기 돌아옴' }), tNote = JSON.stringify(eNote);
ok(same(keys(eNote), ENVELOPE_KEYS_NOTE) && tNote.endsWith(`"memdb_note":"[기억] Claude: 기억 DB 읽기 돌아옴","recall_summary":"${eNote.recall_summary}"}`) && same(keys(envelope({ ...base, error: null, answer: null, bad: null, memdbNote: undefined })), ENVELOPE_KEYS),
  'B10: memdb_note just before recall_summary (recall_summary still last); without a note the keys as before');
// 문구 BC L20: shape_dropped (what shape() took out) after memdb_note, before recall_summary; only with an answer (no error)
const eDrop = envelope({ ...base, error: null, answer: { decision: 'keep' }, bad: null, memdbNote: 'n', shapeDropped: 'step.count 2.5 뺌 / x' }), tDrop = JSON.stringify(eDrop);
ok(same(keys(eDrop), [...ENVELOPE_KEYS.slice(0, -1), 'memdb_note', 'shape_dropped', 'recall_summary']) && tDrop.endsWith(`"memdb_note":"n","shape_dropped":"step.count 2.5 뺌 / x","recall_summary":"${eDrop.recall_summary}"}`)
  && same(keys(envelope({ ...base, error: null, answer: { decision: 'keep' }, bad: null, shapeDropped: undefined })), ENVELOPE_KEYS)
  && same(keys(envelope({ ...base, error: 'parse', answer: null, bad: 'bad decision', shapeDropped: 'x' })), ENVELOPE_KEYS),
  'L20: shape_dropped just before recall_summary; none or an error: the keys as before');
{
  const max = 'p:' + '😀'.repeat(29);
  ok(aboutKey(max) === max && aboutKey(max + 'x') === null
    && same(aboutKeys(['\u0085n: A', 'n:A', 'n:a', 'o:007', 'o:7']), ['n:A', 'n:a', 'o:7']), 'about preserves case, whitespace rules and UTF-16 limit');
  const names = createItemNames({ nodes: { 'o:1': { name: 'Wood', ko: '나무' } } });
  const { answer, drops: nameDrops, error } = names.decodeAnswer({
    decision: 'keep', base: [{ do: 'area_redo', note: '가'.repeat(121) }, { do: 'area_stop', note: null }, { do: 'area_redo', note: null }],
    about: ['n:미등록', 'n:나무', 'n:Wood', 'n:B', 'n:C', 'n:D', 'n:E', 'n:F', 'n:G', 'n:G', 'o:007', 'o:7', 1, 2, 3, 4, 5],
  });
  const drops = [...nameDrops];
  const bad = shape(answer, [], drops);
  const out = envelope({ ...base, error, answer, bad, shapeDropped: dropsText(drops) });
  const expected = ['about 알 수 없는 품목 ‘미등록’. 보고·기억에 나온 이름을 그대로 씀', 'base[0]의 note는 앞 120자만 유지했고 초과분은 잘림',
    'base[1]의 알 수 없는 칸 "note" 뺌(쓸 수 있는 칸: do·at)', 'about[6] "n:G" 뺌(최대 6개까지만 받음)', 'about[7] "o:007" 뺌(최대 6개까지만 받음)',
    'about[9] 1 뺌(글자가 아님)', 'about[10] 2 뺌(글자가 아님)', 'about[11] 3 뺌(글자가 아님)', '외 2개'].join(' / ');
  ok(!bad && out.ok && nameDrops.length === 1 && out.shape_dropped === expected && out.answer.about[0] === 'n:Wood'
    && out.answer.base[0].note === '가'.repeat(120), 'name drops precede shape drops in a single capped envelope field', out.shape_dropped);
}
const eParse = envelope({ ...base, error: 'parse', answer: { decision: 'nope' }, bad: 'bad decision' });
ok(eParse.ok === false && eParse.answer === null && eParse.detail === 'bad decision' && same(keys(eParse), ENVELOPE_KEYS), 'parse: answer null, detail = the shape error, same keys');
const eLoop = envelope({ ...base, error: 'timeout', answer: null, bad: null, loop: { ...loopOk, error: 'timeout', detail: '판단 마감' } });
ok(eLoop.detail === '판단 마감' && eLoop.error === 'timeout', 'loop error (not cli): detail from the loop');
const eCli = envelope({ ...base, error: 'limit', answer: null, bad: null, loop: { ...loopOk, error: 'cli' }, r: { ok: false, text: '', detail: 'usage limit ' + 'x'.repeat(400) + ' API_KEY' } });
ok(eCli.detail === ('usage limit ' + 'x'.repeat(400)).slice(0, 300) && eCli.stderr_api_override === true && eCli.raw === '' && eCli.answer_chars === 0, 'cli error: detail = CLI detail cut at 300, api-key note seen');
ok(envelope({ ...base, error: null, answer: {}, bad: null, r: { text: 'x'.repeat(2000) } }).raw.length === 1500, 'raw cut at 1500');

console.log('error envelopes');
for (const [name, [got, status, body]] of Object.entries(ERRORS)) {
  ok(got.status === status && same(keys(got), ['status', 'out']) && same(got.out, body) && same(keys(got.out), keys(body)), `${name}: ${status} ${JSON.stringify(body).slice(0, 90)}`, JSON.stringify(got));
}

// ---- plan() with a mocked preflight and a fake chat: the early returns and the logs
console.log('plan() early returns and logs');
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'bridge-protocol-'));
const MEMBERS = { claude: { cli: 'claude', name: 'Claude' }, gpt: { cli: 'codex', name: 'ChatGPT' } };
const health = { claude: { found: true, login: true, subscriptionOk: true } };
const logs = [], recalls = [];
let release = null;
const fake = async (member, brief, turn) => {
  if (turn.includes('"trigger":"slow"')) await new Promise((r) => (release = r));
  if (turn.includes('"trigger":"cli_fail"')) return { ok: false, text: '', ms: 20, detail: 'not logged in: claude 토큰이 만료됨 — setup.cmd login claude', detail_raw: 'exit 1; 401 unauthorized', usage: null, model: 'fake-model', effort: 'low' };
  if (turn.includes('"trigger":"pref_log"')) return { ok: true, text: JSON.stringify({ decision: 'keep', order: 'done', plan_pref: { add: '북쪽에 밭 넓게', redesign: 'base' }, say: '적어 둘게', why: '선호 반영' }), ms: 20, detail: '', usage: { input: 5, output: 1 }, model: 'fake-model', effort: 'low' };
  if (turn.includes('"trigger":"retreat_log"')) return { ok: true, text: JSON.stringify({ decision: 'keep', retreat: { hp_pct: 55, hits: 3, min_potions: 1200, ally_down: 5, bad_key: 1 }, why: '도주 기준 조정' }), ms: 20, detail: '', usage: { input: 5, output: 1 }, model: 'fake-model', effort: 'low' };
  return { ok: true, text: JSON.stringify({ decision: 'hold', why: 'w', say: 's' }), ms: 20, detail: '', usage: { input: 5, output: 1 }, model: 'fake-model', effort: 'low' };
};
const busy = new Set();
const plan = createPlan({ MEMBERS, cfg: { prefetchTtlMin: 30, aiPlayers: T, recall: true }, call: fake, game: null,
  briefFor: () => 'BRIEF', busy, preflight: { check: async (id) => health[id] }, log: (o) => logs.push(o), recallLog: (o) => recalls.push(o) });
const req = (trigger, extra = {}) => ({ member: 'claude', world: 'not-a-world', report_id: 11, goal_rev: 2, report: { wake: { trigger } }, ...extra });
const p400 = await plan(req('x', { member: 'nobody' }));
ok(p400.status === 400 && same(p400.out, { ok: false, error: 'unknown member', detail: 'members: claude, gpt' }), 'unknown member: 400');
const slow = plan(req('slow'));
await new Promise((r) => setTimeout(r, 20));
const p409 = await plan(req('second'));
ok(p409.status === 409 && same(p409.out, { ok: false, error: 'busy' }) && busy.has('claude'), 'same member while busy: 409');
release(); const pSlow = await slow;
ok(pSlow.status === 200 && !busy.has('claude'), 'busy released after the decision');
const p200 = await plan(req('goal_done'));
ok(p200.status === 200 && same(keys(p200.out), ENVELOPE_KEYS) && p200.out.ok && p200.out.answer.decision === 'hold' && p200.out.report_id === 11 && p200.out.goal_rev === 2, '200: envelope keys in order, answer, report_id/goal_rev echoed');
const asLine = (o) => JSON.parse(JSON.stringify(o));   // what log() writes: undefined fields dropped
const l200 = asLine(logs.at(-1));
ok(same(keys(l200), PLAN_LOG_KEYS.filter((k) => k !== 'prefetch')) && l200.mem_note === 'memory: world id not usable' && l200.no_search === true && l200.trigger === 'goal_done',
  'plan.jsonl line: keys in order (mem_note set, no prefetch)', keys(l200).join(','));
ok(recalls.length === 0, 'no recall.jsonl line without rounds or prefetch');
const pPref = await plan(req('pref_log'));
const lPref = asLine(logs.at(-1));
ok(pPref.status === 200 && pPref.out.ok && same(pPref.out.answer.plan_pref, { add: ['북쪽에 밭 넓게'], redesign: 'base' }) && same(lPref.answer.plan_pref, { add: ['북쪽에 밭 넓게'], redesign: 'base' }),
  'plan() shapes plan_pref and writes answer.plan_pref into plan.jsonl', JSON.stringify(lPref.answer));
const pRetreat = await plan(req('retreat_log'));
const lRetreat = asLine(logs.at(-1));
ok(pRetreat.status === 200 && pRetreat.out.ok
  && same(pRetreat.out.answer.retreat, { hp_pct: 55, hits: 3, min_potions: 1200, ally_down: 5 })
  && same(lRetreat.answer.retreat, { hp_pct: 55, hits: 3, min_potions: 1200, ally_down: 5 })
  && String(pRetreat.out.shape_dropped || '').includes('retreat의 알 수 없는 칸 "bad_key"'),
  'plan() shapes retreat, keeps valid keys without upper cap on min_potions/ally_down, drops bad keys via shape_dropped, and logs answer.retreat',
  JSON.stringify({ out: pRetreat.out, log: lRetreat.answer }));
{
  const R = [
    [{ decision: 'keep', retreat: { hp_pct: 0, hits: 0, potion_pct: 0, min_potions: 0, ally_down: 0 } }, { hp_pct: 0, hits: 0, potion_pct: 0, min_potions: 0, ally_down: 0 }, []],
    [{ decision: 'keep', retreat: { hp_pct: 95, hits: 4, potion_pct: 95, min_potions: 1200, ally_down: 5 } }, { hp_pct: 95, hits: 4, potion_pct: 95, min_potions: 1200, ally_down: 5 }, []],
    [{ decision: 'keep', retreat: null }, {}, []],
    [{ decision: 'keep', retreat: {} }, {}, []],
    [{ decision: 'keep', retreat: { hp_pct: 55, hits: null } }, { hp_pct: 55 }, []],
    [{ decision: 'keep', retreat: { hits: null } }, undefined, []],
    [{ decision: 'keep', retreat: { hp_pct: 96, hits: 5, potion_pct: -1, min_potions: -1, ally_down: 1.5, extra: 2 } }, undefined, [
      'retreat.hp_pct 96 뺌(값은 0~95 정수)',
      'retreat.hits 5 뺌(값은 0~4 정수)',
      'retreat.potion_pct -1 뺌(값은 0~95 정수)',
      'retreat.min_potions -1 뺌(값은 0 이상의 정수)',
      'retreat.ally_down 1.5 뺌(값은 0 이상의 정수)',
      'retreat의 알 수 없는 칸 "extra" 뺌(쓸 수 있는 칸: hp_pct·hits·potion_pct·min_potions·ally_down)',
    ]],
    [{ decision: 'keep', retreat: [55], say: '유지' }, undefined, [
      'retreat [55] 뺌(객체가 아님: {"hp_pct","hits","potion_pct","min_potions","ally_down"} 꼴)',
    ]],
    [{ decision: 'set', goal: { do: 'explore' }, retreat: { hp_pct: 40, bad: 'x', hits: '2' } }, { hp_pct: 40 }, [
      'retreat의 알 수 없는 칸 "bad" 뺌(쓸 수 있는 칸: hp_pct·hits·potion_pct·min_potions·ally_down)',
      'retreat.hits "2" 뺌(값은 0~4 정수)',
    ]],
  ];
  const bad = [];
  for (const [ans, want, wantDrops] of R) {
    const drops = [];
    const err = shape(ans, [], drops);
    if (err !== null || !same(ans.retreat, want) || !same(drops, wantDrops)) {
      bad.push(`${JSON.stringify(ans)} err=${err} drops=${JSON.stringify(drops)}`);
    }
  }
  ok(!bad.length, `shape() retreat table (${R.length} cases): partial drop without rejecting answer, null/{} clear, no upper cap on min_potions/ally_down`, bad.join('; '));
}
const pFail = await plan(req('cli_fail'));
const lFail = asLine(logs.at(-1));
ok(pFail.status === 200 && pFail.out.error === 'login' && !('detail_raw' in pFail.out) && lFail.detail_raw === 'exit 1; 401 unauthorized', 'detail_raw is written to plan.jsonl and not in the mod envelope');
const cases = [
  ['spawn', { found: false }, 503, { ok: false, error: 'spawn', detail: 'claude CLI not found' }],
  ['spawn-detail', { found: false, detail: 'spawn: claude 실행 파일 없음 — setup.cmd init' }, 503, { ok: false, error: 'spawn', detail: 'spawn: claude 실행 파일 없음 — setup.cmd init' }],
  ['login', { found: true, login: false, authNote: 'expired' }, 503, { ok: false, error: 'login', detail: 'expired' }],
  ['auth', { found: true, login: true, subscriptionOk: false, authMethod: 'apiKey' }, 503, { ok: false, error: 'auth', detail: 'claude: authMethod=apiKey (refusing: not the subscription)' }],
  ['auth-detail', { found: true, login: true, subscriptionOk: false, detail: 'codex가 ChatGPT 로그인이 아님 — setup.cmd login codex' }, 503, { ok: false, error: 'auth', detail: 'codex가 ChatGPT 로그인이 아님 — setup.cmd login codex' }],
];
for (const [name, h, status, out] of cases) {
  health.claude = h; const n = logs.length;
  const p = await plan(req('auto_on'));
  ok(p.status === status && same(p.out, out) && !busy.has('claude') && logs.length === n, `preflight ${name}: ${status}, no log line, busy released`);
}

// ---- preflight with mocked llm (no CLI is run)
console.log('preflight with mocked llm');
let checkCalls = 0;
const mockStatuses = {
  claude: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'low', ready: true, error: null, detail: '' },
  gpt: { way: 'codex-cli', model: 'gpt-6.1-terra', effort: 'low', ready: false, error: 'auth', detail: 'codex가 ChatGPT 로그인이 아님 — setup.cmd login codex' },
  gemini: { way: 'openai-api', model: 'gpt-6.1-terra', effort: 'low', ready: false, error: 'login', detail: 'not logged in: OpenAI API 키 없음 — setup.cmd key openai' },
  grok: { way: 'codex-cli', model: 'gpt-6.1-terra', effort: 'low', ready: false, error: 'spawn', detail: 'spawn: codex 실행 파일 없음 — setup.cmd init' },
};
const mockLlm = { status: (id) => mockStatuses[id], check: async () => { checkCalls++; return {}; } };
const PM = { claude: { cli: 'claude', way: 'claude-cli' }, gpt: { cli: 'codex', way: 'codex-cli' }, gemini: { cli: 'openai-api', way: 'openai-api' }, grok: { cli: 'codex', way: 'codex-cli' } };
const pb = new Set(['gpt']);
const pre = createPreflight({ MEMBERS: PM, llm: mockLlm, busy: pb, fake: false, versions: { 'claude-cli': '2.1.335', 'codex-cli': '0.167.0-alpha.4.1' }, testedVersions: { 'claude-cli': '2.1.335', 'codex-cli': '0.167.0-alpha.4.0' } });
const mc = await pre.check('claude');
ok(mc.found && mc.login && mc.subscriptionOk && !('skip' in mc) && !('maxPct' in mc) && mc.ok && checkCalls === 1, 'claude: ready, llm.check() runs once, no legacy skip/maxPct');
const mg = await pre.check('gpt');
ok(mg.found && mg.login && !mg.subscriptionOk && mg.error === 'auth' && mg.detail === 'codex가 ChatGPT 로그인이 아님 — setup.cmd login codex' && !mg.ok && checkCalls === 2, 'gpt: auth error maps to subscriptionOk false, keeps layer detail, and triggers R5 way recheck');
const ma = await pre.check('gemini');
ok(ma.found && !ma.login && ma.error === 'login' && /OpenAI API 키 없음/.test(ma.detail) && !ma.ok && checkCalls === 3, 'gemini: login error maps to login false and triggers R5 way recheck');
const mk = await pre.check('grok');
ok(!mk.found && !mk.login && mk.error === 'spawn' && /codex 실행 파일 없음/.test(mk.detail) && !mk.ok && checkCalls === 3, 'grok: spawn error maps to found false without recheck');
const hh = pre.health();
ok(hh.ok === true && same(hh.busy, ['gpt']) && same(keys(hh.members), ['claude', 'gpt', 'gemini', 'grok']) && hh.cli_versions['claude-cli'] === '2.1.335' && /확인된 판과 다름/.test(hh.version_warning || ''), 'health: ok when one member is, busy listed, cli_versions and version_warning', JSON.stringify(hh));
const callsBeforeFake = checkCalls;
const pf = createPreflight({ MEMBERS: PM, llm: mockLlm, busy: pb, fake: true });
const mf = await pf.check('grok');
ok(mf.found && mf.login && mf.subscriptionOk && !('skip' in mf) && !('maxPct' in mf) && checkCalls === callsBeforeFake, 'fake mode: no llm.check(), fixed ready health');
fs.rmSync(T, { recursive: true, force: true });

// ---- fixture envelopes (refactor S1, test/fixtures/plan/*.json): checked when present
console.log('fixtures');
const FIX = process.env.PLAN_FIXTURES ? path.resolve(process.env.PLAN_FIXTURES) : path.join(HERE, 'fixtures', 'plan');   // PLAN_FIXTURES: another tree's fixtures
if (!fs.existsSync(FIX)) console.log(`  [SKIP] ${path.relative(path.join(HERE, '..'), FIX)} not here (written by the C# worker in S1; checked after the merge)`);
else {
  const ERR_KEYS = { ...Object.fromEntries(Object.values(ERRORS).map(([g]) => [g.out.error, keys(g.out)])), limit: ['ok', 'error', 'detail', 'retry_after_s'] };
  const files = fs.readdirSync(FIX).filter((f) => f.endsWith('.json') && !f.endsWith('.expect.json'));
  let checked = 0, skipped = 0;
  for (const f of files) {
    let j; try { j = JSON.parse(fs.readFileSync(path.join(FIX, f), 'utf8').replace(/^﻿/, '')); } catch { j = null; }
    const b = j && typeof j === 'object' && Number.isInteger(j.status) && j.body && typeof j.body === 'object' ? j.body : j;
    if (!b || typeof b !== 'object' || Array.isArray(b)) { skipped++; continue; }   // not an envelope (cut body, html, empty): the mod's side only
    const k = keys(b);
    const full = 'recall_summary' in b || 'answer' in b;
    const want = full ? ENVELOPE_KEYS_NOTE : ERR_KEYS[b.error];
    if (!want) { ok(false, `${f}: an error envelope the bridge never sends (error ${JSON.stringify(b.error)})`); continue; }
    const extra = k.filter((x) => !want.includes(x));
    const order = k.every((x, i) => i === 0 || want.indexOf(k[i - 1]) < want.indexOf(x));
    const missing = want.filter((x) => !k.includes(x) && x !== 'memdb_note');
    ok(!extra.length && order, `${f}: keys in the bridge's order${missing.length ? ` (not in the fixture: ${missing.join(',')})` : ''}`, `extra ${extra.join(',')}; keys ${k.join(',')}`);
    checked++;
  }
  console.log(`  fixtures: ${checked} envelopes checked, ${skipped} not JSON objects (skipped)`);
}

console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
