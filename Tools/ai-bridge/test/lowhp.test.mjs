// 늦은 감지 · 낮은 체력 (2026-11-28, 설계 4판 ④a): the brief side of the low_hp trigger — the trigger list and the
// low-health line of the brief (facts and choices only). Pure functions only.
// Run: node test/lowhp.test.mjs
import fs from 'node:fs';
import path from 'node:path';
import { withQueryGuide } from '../memory.mjs';
import { fileURLToPath } from 'node:url';
import { splitBrief, dropRules } from '../select-brief.mjs';
import { STATES, situationsOf, loadTable } from '../select-retrieve.mjs';
import { readVitalsFacts } from '../vitalsfacts.mjs';
import { vitalsFrom } from './vitals-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

console.log('the brief');
const S = splitBrief(withQueryGuide(fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8')));
const wake = S.chunks.find((c) => c.id === 'b.f.wake');
ok(S.ok && S.notes.length === 0, `LHB2 the brief splits as its table says (${S.why || ''}${S.notes.join('; ')})`);
ok(wake && wake.text.includes('low_hp 체력이 최대의 35% 이하인데 가방에 규칙 단계가 먹을 회복 음식이 없음'), 'LHB2 the trigger list names low_hp and what it means');
ok(wake && wake.text.includes('low_hunger 배고픔이 25 이하인데 가방에 규칙 단계가 먹을 음식이 없음'), 'LHB2b the trigger list names low_hunger and what it means');
const brief = fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8');
const low = brief.split('\n').find((l) => l.startsWith('- 체력이 낮고 위험해 보이면'));
ok(low && low.includes('decision hold') && low.includes('서서 기다리는(decision hold) 동안 체력은 그대로다'), 'LHB3 the low-health line distinguishes decision hold and says what it does to health', low);
ok(low && !/하지 마|금지|반드시/.test(low), 'LHB3 no order in it (facts and choices only)', low);
const lowVf = readVitalsFacts(vitalsFrom({ state: { body: { me: { hp: '35/100' } } } }));
const highVf = readVitalsFacts(vitalsFrom({ state: { body: { me: { hp: '80/100' } } } }));
ok(STATES.low_hp({}, null, lowVf) && !STATES.low_hp({}, null, highVf)
  && !dropRules({ wake: { trigger: 'low_hp' }, timeline: [], state: { work: {}, body: {}, world: {} }, recent: {} }, { vitalsFacts: vitalsFrom({ state: { body: { me: { hp: '35/100' } } } }) }).has('b.avoid'),
  'LHB4 low_hp state and b.avoid retention read body.vitals_facts');
const lhSit = situationsOf({ wake: { trigger: 'low_hunger' }, timeline: [], state: { work: {}, body: {}, world: {} }, recent: {} }, loadTable());
ok(lhSit.situations.includes('low_hunger') && lhSit.goals.has('take') && lhSit.goals.has('cook') && lhSit.goals.has('gather'),
  'LHB5 low_hunger trigger activates low_hunger situation and take/cook/gather goals', `${lhSit.situations.join(',')} | ${[...lhSit.goals.keys()].join(',')}`);

console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
