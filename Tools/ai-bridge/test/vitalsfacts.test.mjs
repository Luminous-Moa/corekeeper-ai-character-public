// vitalsfacts.test.mjs — unit and integration checks for body.vitals_facts v1 (vitalsfacts.mjs), no-fallback rules,
// conservative safety-chunk retention and 3-tier priority (!vf.known < hints.drop < ask), and stage-5 6-scene checks.
// Run: node test/vitalsfacts.test.mjs
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import {
  VITALS_FACTS_V, readVitalsFacts, hpRatio, tileOf,
  downsNearFromVitals, openGraves, lastFightEnemy, lastFellTile, lastDownKiller,
} from '../vitalsfacts.mjs';
import { splitBrief, dropRules, composeBrief } from '../select-brief.mjs';
import { STATES, situationsOf, retrieve, loadTable, DOWN_RADIUS, DOWN_RECENT_H } from '../select-retrieve.mjs';
import { createSelector } from '../select.mjs';
import { situationState, fallbackQueries, codeQueries } from '../front.mjs';
import { vitalsFrom } from './vitals-fixture.mjs';
import { goalFrom } from './goal-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const briefRaw = fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8');
const table = loadTable();

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => {
  checks++;
  if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); }
  else console.log(`  [OK] ${what}`);
};

// ---- 1. readSide 5 branches (valid v1, missing, wrong v, bad hp, corrupted required fields)
const validV1 = vitalsFrom({
  wake: { trigger: 'periodic' },
  timeline: [],
  state: { work: {}, body: { me: { hp: '120/120', tile: '12,-8' } }, world: { can_do: { recover_grave: false } } },
  recent: {},
});
{
  const rOk = readVitalsFacts(validV1);
  ok(VITALS_FACTS_V === 1 && rOk.known && rOk.warning === '' && rOk.hp.now === 120 && rOk.hp.max === 120 && rOk.tile[0] === 12 && rOk.tile[1] === -8,
    'VF1 valid v1 parses known:true with empty warning');

  const rMiss = readVitalsFacts(undefined);
  const rVer = readVitalsFacts({ ...validV1, v: 99 });
  const rBadHp = readVitalsFacts({ ...validV1, hp: { now: '47', max: 120 } });
  const rBadLosses = readVitalsFacts({ ...validV1, losses: {} });
  const rNoGraveBool = readVitalsFacts({ ...validV1, can_recover_grave: undefined });
  const rBadFights = readVitalsFacts({ ...validV1, fights: null });
  const rBadDowns = readVitalsFacts({ ...validV1, downs: 'bad' });
  const rBadOpen = readVitalsFacts({ ...validV1, open_requests: 0 });
  ok(!rMiss.known && rMiss.warning.includes('body.vitals_facts missing')
    && !rVer.known && rVer.warning.includes('v 99')
    && !rBadHp.known && rBadHp.warning.includes('invalid hp')
    && !rBadLosses.known && rBadLosses.warning.includes('invalid losses')
    && !rNoGraveBool.known && rNoGraveBool.warning.includes('invalid can_recover_grave')
    && !rBadFights.known && rBadFights.warning.includes('invalid fights')
    && !rBadDowns.known && rBadDowns.warning.includes('invalid downs')
    && !rBadOpen.known && rBadOpen.warning.includes('invalid open_requests'),
    'VF2 strict readSide rejects missing, version mismatch, bad hp, and corrupted required fields');
}

// ---- 2. Query helpers (hpRatio, tileOf, downsNearFromVitals 5/9 keys, openGraves, lastFightEnemy, lastFellTile, lastDownKiller)
{
  const low = readVitalsFacts(vitalsFrom({ state: { body: { me: { hp: '59/100', tile: '-4,6' } } } }));
  const okHp = readVitalsFacts(vitalsFrom({ state: { body: { me: { hp: '60/100', tile: '0,0' } } } }));
  const unk = readVitalsFacts(null);
  ok(hpRatio(low) < 0.6 && hpRatio(okHp) === 0.6 && hpRatio(unk) === null,
    'VF3 hpRatio respects 0.6 boundary and returns null when unknown');
  ok(JSON.stringify(tileOf(low)) === '[-4,6]' && tileOf(unk) === null,
    'VF4 tileOf returns [x,y] or null');

  // downsNearFromVitals: 0 coordinate rows -> 5 keys, tied: false even on back_up
  const noSpot = readVitalsFacts(vitalsFrom({ recent: { downs: [{ id: 1, text: '깨진 줄' }] } }));
  const d0 = downsNearFromVitals(noSpot, { radius: DOWN_RADIUS, hours: DOWN_RECENT_H, trigger: 'back_up' });
  ok(JSON.stringify(Object.keys(d0)) === '["n","recent","total","idx","tied"]' && d0.n === 0 && d0.total === 1 && d0.tied === false,
    'VF5 downsNearFromVitals with 0 spot rows returns 5 keys and tied:false even on back_up', JSON.stringify(d0));

  // downsNearFromVitals: 1+ rows -> 9 keys, radius 6, 24h, non-tile: at, original idx before filtering
  const vf3 = readVitalsFacts({
    ...validV1,
    hp: { ...validV1.hp, tile: [0, 0] },
    downs: [
      { unix: 0, wall: '', spot: null, killer: '', enemies: [] },
      { unix: 1796400000, wall: '2026-12-05 00:00:00', spot: [-61.2, 20.4], killer: 'SlimeBoss', enemies: ['SlimeBoss'] },
      { unix: 1796480000, wall: '2026-12-05 22:13:20', spot: [-60.2, 20.4], killer: 'SlimeBoss', enemies: ['SlimeBoss'] },
      { unix: 1796483500, wall: '2026-12-06 00:11:40', spot: [-61.2, 20.4], killer: 'SlimeBoss', enemies: ['SlimeBoss'] },
    ],
  });
  const d1 = downsNearFromVitals(vf3, { radius: DOWN_RADIUS, hours: DOWN_RECENT_H, trigger: 'back_up' });
  ok(JSON.stringify(Object.keys(d1)) === '["n","recent","total","at","radius","first","last","tied","idx"]'
    && d1.n === 3 && d1.recent === 3 && d1.total === 4 && d1.at === '-61,20' && !d1.at.startsWith('tile:')
    && d1.tied === true && JSON.stringify(d1.idx) === '[1,2,3]',
    'VF6 downsNearFromVitals returns 9 keys, non-tile at, original vf.downs idx', JSON.stringify(d1));

  // openGraves (itemsCount), lastFightEnemy, lastFellTile, lastDownKiller
  const vfFull = readVitalsFacts({
    ...validV1,
    fights: [{ unix: 1796484398, ago_s: 2, secs: 1.4, top_enemy: 'MushroomBrute', enemies: { MushroomBrute: 1 }, fell: {}, downs: 0, damage: 72, end_hp: 48, max_hp: 120 }],
    downs: [{ unix: 1796483500, wall: '2026-12-06 00:11:40', spot: [-61.2, 20.4], killer: 'SlimeBoss', enemies: ['SlimeBoss'] }],
    losses: [
      { down: 1, ago_s: 900, fell: [-61, 20], items_count: 3, grave: { found: true, gone: false, state: '남아 있음(마지막으로 본 때 기준)', at: [-62, 11], recover_downs: 0 }, ground_left: true, ground_near: 'tile:-62,11' },
      { down: 2, ago_s: 100, fell: [-10, 5], items_count: 1, grave: { found: true, gone: true, state: '없어짐(그 자리에서 더는 보이지 않음)', at: [-10, 5], recover_downs: 0 }, ground_left: false, ground_near: '' },
    ],
  });
  const gs = openGraves(vfFull);
  ok(gs.length === 1 && gs[0].at === 'tile:-62,11' && gs[0].itemsCount === 3
    && lastFightEnemy(vfFull) === 'MushroomBrute'
    && lastFellTile(vfFull) === 'tile:-10,5'
    && lastDownKiller(vfFull) === 'SlimeBoss',
    'VF7 openGraves(itemsCount), lastFightEnemy, lastFellTile, lastDownKiller');
}

// ---- 3. No fallback to report text (even if report text says low hp / graves / fights / downs)
{
  const lyingReport = {
    wake: { trigger: 'periodic' },
    timeline: [
      { kind: 'fight', id: 1, text: '2초 전 끝, 1초: MushroomBrute. 쓰러진 적 없음. 나 쓰러짐 1번' },
      { kind: 'down', id: 2, text: '2026-12-06 00:11:40 (-61.2,20.4) 적 SlimeBoss의 공격' },
    ],
    state: {
      work: {},
      body: {
        me: { hp: '10/100', tile: '1,2' },
        lost_on_down: [{ down: 1, fell_at: 'tile:-61,20', items: { CopperOre: 3 }, grave: { at: 'tile:-62,11', state: '남아 있음' } }],
      },
      world: { can_do: { recover_grave: true } },
    },
    recent: {
      downs: [{ id: 1, text: '2026-12-06 00:10:00 (-61.2,20.4) 적 SlimeBoss의 공격' }],
    },
  };
  const sitUnk = situationsOf({ ...lyingReport, wake: { trigger: 'back_up' } }, table, [], null, null);
  ok(!sitUnk.situations.includes('low_hp') && !sitUnk.situations.includes('lost_items') && !sitUnk.situations.includes('downs_repeat'),
    'VF8 situationsOf never falls back to report text when vitals_facts is missing', sitUnk.situations.join(','));
  ok(!situationState(lyingReport, { vitalsFacts: null }).includes('남은 무덤')
    && JSON.stringify(fallbackQueries({ ...lyingReport, wake: { trigger: 'fight_end' } }, { vitalsFacts: null })) === '[]'
    && JSON.stringify(codeQueries({ ...lyingReport, wake: { trigger: 'back_up' } }, { vitalsFacts: null })) === '[{"q":"near","place":"here","radius":24,"show":["down","fight","avoid"]},{"q":"when","ago_min":[30,0],"kind":"down"}]',
    'VF9 front.mjs situationState / fallbackQueries / codeQueries never fall back to report text');
}

// ---- 4. Conservative safety-chunk retention on !vf.known and 3-tier priority (!vf.known < hints.drop < ask)
{
  const calmReport = { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '120/120' } }, world: {} }, recent: {} };
  const dropNormal = dropRules(calmReport, { vitalsFacts: validV1 });
  ok(dropNormal.has('b.do.grave') && dropNormal.has('b.avoid') && dropNormal.has('b.problem') && dropNormal.has('b.r.problem'),
    'VF10 known healthy vitals drops b.do.grave, b.avoid, b.problem, b.r.problem');

  // Missing or corrupted vitals_facts keeps safety chunks conservatively
  for (const [label, bad] of [['missing', null], ['wrong v', { ...validV1, v: 99 }], ['losses:{}', { ...validV1, losses: {} }], ['no can_recover_grave', { ...validV1, can_recover_grave: undefined }]]) {
    const d = dropRules(calmReport, { vitalsFacts: bad });
    ok(!d.has('b.do.grave') && !d.has('b.avoid') && !d.has('b.problem') && !d.has('b.r.problem'),
      `VF11 !vf.known (${label}) conservatively keeps safety chunks`, [...d].join(','));
  }

  // 3-tier priority on composeBrief final sections: !vf.known < hints.drop < ask (test with fixed stripped for b.do.grave)
  const mapVf = JSON.parse(fs.readFileSync(path.join(HERE, '..', 'brief-sections.json'), 'utf8'));
  for (const c of mapVf.chunks) delete c.fixed;
  const Snf = splitBrief(briefRaw, mapVf);
  const b1 = composeBrief(Snf, { report: calmReport, name: 'Claude', vitalsFacts: null });
  const b2 = composeBrief(Snf, { report: calmReport, name: 'Claude', vitalsFacts: null, hints: { drop: ['b.do.grave', 'b.avoid'] } });
  const b3 = composeBrief(Snf, { report: calmReport, name: 'Claude', vitalsFacts: null, hints: { drop: ['b.do.grave', 'b.avoid'] }, ask: ['b.do.grave'] });
  ok(b1.sections.includes('b.do.grave') && b1.sections.includes('b.avoid')
    && !b2.sections.includes('b.do.grave') && !b2.sections.includes('b.avoid')
    && b3.sections.includes('b.do.grave') && !b3.sections.includes('b.avoid'),
    'VF12 composeBrief priority: !vf.known conservative keep < hints.drop < ask');
}

// ---- 5. Stage 5 6-scene coverage + sel.log.vitals_facts_warning
{
  const sel = createSelector({ game: null, briefRaw });
  // Scene 2: low_hp 35/120 + still_s 125
  const s2Rep = { wake: { trigger: 'low_hp' }, timeline: [], state: { work: {}, body: { me: { hp: '35/120', tile: '0,0' } }, world: {} }, recent: {} };
  const s2Vf = vitalsFrom(s2Rep, { hp: { now: 35, max: 120, tile: [0, 0], still_s: 125 } });
  const s2 = sel.select({ report: s2Rep, name: 'Claude', vitalsFacts: s2Vf });
  ok(s2.log.situations.includes('low_hp') && s2.log.sections.includes('b.avoid') && s2.log.vitals_facts_warning === undefined,
    'VF13 scene 2 (low_hp): low_hp situation active, b.avoid kept, no warning');

  // Scene 3: short fight_end (< 2s, endHp < 50%) -> fallbackQueries about MushroomBrute
  const s3Rep = { wake: { trigger: 'fight_end' }, timeline: [], state: { work: { plan: { step: 1, of: 1, now: 'home', next: [] } }, body: {}, world: {} }, recent: {} };
  const s3Vf = { ...validV1, fights: [{ unix: 1796484398, ago_s: 2, secs: 1.4, top_enemy: 'MushroomBrute', enemies: { MushroomBrute: 1 }, fell: {}, downs: 0, damage: 72, end_hp: 48, max_hp: 120 }] };
  const s3Fq = fallbackQueries(s3Rep, { vitalsFacts: s3Vf, goalFacts: goalFrom(s3Rep) });
  ok(JSON.stringify(s3Fq) === '[{"q":"about","target":"MushroomBrute"},{"q":"goal","key":"g:home"}]',
    'VF14 scene 3 (short fight_end): fallbackQueries uses vitals_facts top_enemy', JSON.stringify(s3Fq));

  // Scene 4: back_up 3 downs + grave items_count 3 + ground leftover
  const s4Rep = {
    wake: { trigger: 'back_up' },
    timeline: [{ kind: 'down', id: 3, text: '2026-12-06 00:11:40 (-61.2,20.4) 적 SlimeBoss의 공격' }],
    state: {
      work: {},
      body: { lost_on_down: [{ down: 1, fell_at: 'tile:-61,20', items: { a: 1, b: 2, c: 3 }, grave: { at: 'tile:-62,11', state: '남아 있음' } }] },
      world: {},
    },
    recent: {
      downs: [
        { id: 1, text: '2026-12-06 00:01:00 (-61.2,20.4) 적 SlimeBoss의 공격' },
        { id: 2, text: '2026-12-06 00:05:00 (-61.0,20.0) 적 SlimeBoss의 공격' },
      ],
    },
  };
  const s4Vf = vitalsFrom(s4Rep, { can_recover_grave: true });
  const s4 = retrieve(s4Rep, { game: null, view: null, table, vitalsFacts: s4Vf });
  ok(s4.situations.includes('downs_repeat') && s4.situations.includes('lost_items')
    && situationState(s4Rep, { vitalsFacts: s4Vf }).includes('남은 무덤: tile:-62,11(3종)')
    && JSON.stringify(codeQueries(s4Rep, { vitalsFacts: s4Vf })).includes('"target":"SlimeBoss"'),
    'VF15 scene 4 (back_up): all served by vitals_facts');

  // Scene 6: corrupted vitals_facts logs vitals_facts_warning and keeps varying safety chunks (b.avoid) vs healthy control
  const s6Rep = { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '120/120' } }, world: {} }, recent: {} };
  const s6 = sel.select({ report: s6Rep, name: 'Claude', vitalsFacts: { ...validV1, losses: {} } });
  const s6Good = sel.select({ report: s6Rep, name: 'Claude', vitalsFacts: validV1 });
  ok(typeof s6.log.vitals_facts_warning === 'string' && s6.log.vitals_facts_warning.includes('invalid losses')
    && s6.log.sections.includes('b.avoid') && s6.log.varying_ids.includes('b.avoid')
    && !s6Good.log.sections.includes('b.avoid') && !s6Good.log.vitals_facts_warning,
    'VF16 scene 6 (corrupted v1): records vitals_facts_warning and keeps varying safety chunks vs healthy control');
}

console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
