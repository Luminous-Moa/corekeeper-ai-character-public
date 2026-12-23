// stage-rules.test.mjs — schema and rule-word checks for every stage in stage-rules.json, plus stage 5's 0->0 check.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { mkTemp } from '../../test-tmp.mjs';
import { FACTS, LIST_HASH, parsePrompt, measure, findLegacy8cHits, normalizeEvent8c, isKeptPrefix8cEvent, isStructured8cEvent, summarizeEvents8c } from '../facts.mjs';
import { diffReport8c, diffReport7b, diffReports, parseGList } from '../firstreport.mjs';
import { loadStageRules, loadKinds, kindOf, placeMatches, judge, metrics, metricsSingle } from '../metrics.mjs';
import { loadTree, rebuildScene } from '../rebuild.mjs';
import { PHRASE_CHECKS } from '../live-audit.mjs';
import { REPO } from '../fixture.mjs';
import { makePrompt as prompt, makeRebuildScene, worldFacts } from './test-inputs.mjs';

const REQUIRED = ['a', 'b', 'c', 'd', 'e'];
const RULE_WORDS = new Set(['down', 'not_up', 'zero', 'zero_kept', 'zero_or_down', 'record', 'person']);
const ALLOWED_KEYS = new Set([
  'a', 'b', 'c', 'd', 'e',
  'g', 'g_list', 'overlaps', 'conflicts', 'facts_record', 'allow_lost', 'allow_add', 'except_b3',
]);
const FACT_IDS = new Set(FACTS.map((f) => f.id));

const isPlainObject = (v) => v != null && typeof v === 'object' && !Array.isArray(v);

test('stage-rules.json: every stage has valid a~e, allowed keys, and optional conflicts against facts.mjs', () => {
  const rules = loadStageRules();
  const stages = Object.entries(rules).filter(([k]) => /^(?:\d+[a-z]?|4zone)$/.test(k));
  assert.ok(stages.length >= 6, `expected at least 6 stages, got ${stages.length}`);

  for (const [stage, entry] of stages) {
    assert.ok(isPlainObject(entry), `stage ${stage} must be an object`);
    for (const k of REQUIRED) {
      assert.ok(Object.hasOwn(entry, k), `stage ${stage} missing required key '${k}'`);
      assert.ok(RULE_WORDS.has(entry[k]), `stage ${stage}.${k} has unknown rule word '${entry[k]}'`);
    }
    for (const k of Object.keys(entry)) {
      assert.ok(ALLOWED_KEYS.has(k), `stage ${stage} has unsupported key '${k}'`);
    }
    if (entry.g !== undefined) {
      assert.ok(Array.isArray(entry.g), `stage ${stage}.g must be an array`);
      for (const field of entry.g) assert.ok(typeof field === 'string' && field.length > 0, `stage ${stage}.g invalid entry ${field}`);
    }
    if (entry.g_list !== undefined) {
      assert.ok(Array.isArray(entry.g_list), `stage ${stage}.g_list must be an array`);
      for (const spec of entry.g_list) {
        assert.ok(typeof spec === 'string', `stage ${stage}.g_list entry must be a string`);
        const eq = spec.indexOf('=');
        assert.ok(eq > 0 && eq < spec.length - 1, `stage ${stage}.g_list entry '${spec}' must be 'field=regex'`);
        assert.doesNotThrow(() => new RegExp(spec.slice(eq + 1)), `stage ${stage}.g_list regex invalid: ${spec}`);
      }
    }
    if (entry.overlaps !== undefined) {
      assert.ok(isPlainObject(entry.overlaps), `stage ${stage}.overlaps must be an object`);
      for (const [name, word] of Object.entries(entry.overlaps)) {
        assert.ok(RULE_WORDS.has(word), `stage ${stage}.overlaps['${name}'] has unknown rule word '${word}'`);
      }
    }
    if (entry.conflicts !== undefined) {
      assert.ok(isPlainObject(entry.conflicts), `stage ${stage}.conflicts must be an object`);
      for (const [fid, word] of Object.entries(entry.conflicts)) {
        assert.ok(FACT_IDS.has(fid), `stage ${stage}.conflicts key '${fid}' is not in facts.mjs FACTS`);
        assert.ok(RULE_WORDS.has(word), `stage ${stage}.conflicts['${fid}'] has unknown rule word '${word}'`);
      }
    }
    if (entry.facts_record !== undefined) {
      assert.ok(Array.isArray(entry.facts_record), `stage ${stage}.facts_record must be an array`);
      for (const fid of entry.facts_record) assert.ok(FACT_IDS.has(fid), `stage ${stage}.facts_record '${fid}' is not in facts.mjs FACTS`);
    }
    if (entry.allow_lost !== undefined) {
      assert.ok(Array.isArray(entry.allow_lost) && entry.allow_lost.every((x) => typeof x === 'string'), `stage ${stage}.allow_lost must be string[]`);
    }
    if (entry.allow_add !== undefined) {
      assert.ok(Array.isArray(entry.allow_add), `stage ${stage}.allow_add must be an array`);
      for (const reg of entry.allow_add) {
        assert.ok(isPlainObject(reg), `stage ${stage}.allow_add entry must be an object`);
        assert.ok(FACT_IDS.has(reg.fact), `stage ${stage}.allow_add fact '${reg.fact}' is not in FACTS`);
        assert.ok(typeof reg.place === 'string' && reg.place.trim().length > 0, `stage ${stage}.allow_add place must be non-empty string`);
        assert.ok(typeof reg.why === 'string' && reg.why.trim().length > 0, `stage ${stage}.allow_add why must be non-empty string`);
      }
    }
    if (entry.except_b3 !== undefined) {
      assert.equal(typeof entry.except_b3, 'string', `stage ${stage}.except_b3 must be a string`);
    }
  }
});

test('stage 5 rule: b passes when stageKindScenes stays 0 -> 0', () => {
  const rules = loadStageRules();
  assert.ok(rules['5'], 'stage 5 rule must exist');
  assert.equal(rules['5'].b, 'zero_or_down');
  assert.equal(judge(rules['5'].b, 0, 0), 'pass');

  const run = mkTemp('pc-stage5-rule-');
  fs.mkdirSync(path.join(run, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(run, 'prompts', 's1', 'old.txt'), prompt({ me: { hp: '47/124' }, hp_note: '지금 47/124. 체력은 저절로 차지 않음.' }));
  fs.writeFileSync(path.join(run, 'prompts', 's1', 'new.txt'), prompt({ me: { hp: '47/124' }, hp_note: '체력은 저절로 차지 않음.' }));
  const m = metrics({ run, stage: 5 });
  assert.equal(m.old.stageKindScenes, 0);
  assert.equal(m.new.stageKindScenes, 0);
  assert.equal(m.rule.b, 'pass');
});

test('stage 6a rule: string stage "6a" tracks hunger.now 2 -> 1 and rebuildScene forwards body.world_facts', async () => {
  const rules = loadStageRules();
  assert.ok(rules['6a'], 'stage 6a rule must exist');
  assert.equal(rules['6a'].a, 'down');
  assert.equal(rules['6a'].b, 'zero_or_down');

  const run = mkTemp('pc-stage6a-rule-');
  fs.mkdirSync(path.join(run, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(run, 'prompts', 's1', 'old.txt'), prompt({ me: { hunger: 68 }, hunger_note: '지금 68: 보통(효과 없음).' }));
  fs.writeFileSync(path.join(run, 'prompts', 's1', 'new.txt'), prompt({ me: { hunger: 68 }, hunger_note: '보통(효과 없음).' }));
  const m = metrics({ run, stage: '6a' });
  assert.equal(m.old.dup_stage, 1);
  assert.equal(m.new.dup_stage, 0);
  assert.equal(m.rule.a, 'pass');
  assert.equal(m.rule.b, 'pass');

  const t = await loadTree(REPO, null);
  const sc = makeRebuildScene();
  const seenWf = [];
  const spyT = { ...t, asm: { assemble: (o, si) => { seenWf.push(si.worldFacts); return t.asm.assemble(o, si); } } };
  const rebuilt = await rebuildScene(spyT, run, 's1', sc, 'new');
  assert.ok(rebuilt.brief.includes('  - cook:') && Array.isArray(rebuilt.chunks) && !rebuilt.chunks.includes('b.do.cook'), `expected b.do.cook fixed in brief and absent from varying chunks, got ${JSON.stringify(rebuilt.chunks)}`);
  const scNoWf = { ...sc, body: { ...sc.body, world_facts: undefined } };
  const rebuiltNoWf = await rebuildScene(spyT, run, 's1', scNoWf, 'new');
  assert.ok(rebuiltNoWf.brief.includes('  - cook:') && Array.isArray(rebuiltNoWf.chunks) && !rebuiltNoWf.chunks.includes('b.do.cook'), `expected b.do.cook fixed even without world_facts, got ${JSON.stringify(rebuiltNoWf.chunks)}`);
  assert.ok(seenWf[0]?.cook?.has_output === false && seenWf[1] === undefined, 'world_facts must reach assemble when present and stay undefined when missing');
  const { dropRules } = await import('../../ai-bridge/select-brief.mjs');
  assert.ok(dropRules(sc.body.report, { worldFacts: seenWf[0] }).has('b.do.cook') && !dropRules(sc.body.report, { worldFacts: seenWf[1] }).has('b.do.cook'), 'dropRules still drops b.do.cook with calm world_facts and keeps it when missing');
});

test('stage 6b rule: string stage "6b" allows find_alert change and expects c/d/e down', () => {
  const rules = loadStageRules();
  assert.ok(rules['6b'], 'stage 6b rule must exist');
  assert.equal(rules['6b'].a, 'not_up');
  assert.equal(rules['6b'].b, 'zero_or_down');
  assert.equal(rules['6b'].c, 'down');
  assert.equal(rules['6b'].d, 'down');
  assert.equal(rules['6b'].e, 'down');
  assert.deepEqual(rules['6b'].g, ['find_alert']);
  assert.deepEqual(rules['6b'].g_list, []);
});

test('stage 6c rule: string stage "6c" allows farm change and rebuildScene selects b.do.farm from world_facts v3', async () => {
  const rules = loadStageRules();
  assert.ok(rules['6c'], 'stage 6c rule must exist');
  assert.equal(rules['6c'].a, 'not_up');
  assert.equal(rules['6c'].b, 'zero_or_down');
  assert.equal(rules['6c'].c, 'not_up');
  assert.equal(rules['6c'].d, 'not_up');
  assert.equal(rules['6c'].e, 'not_up');
  assert.deepEqual(rules['6c'].g, ['farm']);
  assert.deepEqual(rules['6c'].g_list, []);

  const run = mkTemp('pc-stage6c-rule-');
  const t = await loadTree(REPO, null);
  const mkScene = (world_facts) => makeRebuildScene({
    report: { farm: { plots: 14, in_view: 14, empty: 5, growing: 0, dry: 2, ripe: 3, seeds: 'HeartBerrySeed 4' } },
    world_facts,
  });
  const wfBase = worldFacts();
  const seenWf = [];
  const spyT = { ...t, asm: { assemble: (o, si) => { seenWf.push(si.worldFacts); return t.asm.assemble(o, si); } } };
  const rDrop = await rebuildScene(spyT, run, 's1', mkScene(wfBase), 'new');
  const rKeep = await rebuildScene(spyT, run, 's2', mkScene({ ...wfBase, farm: { has_work: true } }), 'new');
  const rUnk = await rebuildScene(spyT, run, 's3', mkScene(undefined), 'new');
  for (const r of [rDrop, rKeep, rUnk]) {
    assert.ok(r.brief.includes('  - farm: mode(') && Array.isArray(r.chunks) && !r.chunks.includes('b.do.farm'), `expected b.do.farm fixed in brief and absent from varying chunks, got ${JSON.stringify(r.chunks)}`);
  }
  const { dropRules } = await import('../../ai-bridge/select-brief.mjs');
  const rep0 = mkScene(wfBase).body.report;
  assert.ok(dropRules(rep0, { worldFacts: seenWf[0] }).has('b.do.farm'), 'dropRules drops b.do.farm when farm.has_work=false');
  assert.ok(!dropRules(rep0, { worldFacts: seenWf[1] }).has('b.do.farm'), 'dropRules keeps b.do.farm when farm.has_work=true');
  assert.ok(!dropRules(rep0, { worldFacts: seenWf[2] }).has('b.do.farm'), 'dropRules keeps b.do.farm when world_facts missing');
});

test('reverse guard: every FACTS.stage is either "none" or a defined stage key in stage-rules.json', () => {
  const rules = loadStageRules();
  const stageKeys = new Set(Object.keys(rules).filter((k) => /^(?:\d+[a-z]?|4zone)$/.test(k)));
  for (const f of FACTS) {
    const st = String(f.stage);
    assert.ok(st === 'none' || stageKeys.has(st), `FACTS '${f.id}' has unknown stage '${st}'`);
  }
});

test('non-vacuous meta guard: every conflict kind has a synthetic positive trigger, active kinds produce values on live 6a/6b/6c fixtures, and stage rules cover every down/zero_or_down stage', () => {
  const rules = loadStageRules();
  const kinds = loadKinds();
  const SYNTHETIC = {
    'M-a': { me: { gear: '곡괭이 1자루: WoodMiningPick[슬롯 0, 손] 닳음(내구도 18/최대 88)' }, gear_alert: 'WoodMiningPick[슬롯 0] 곧 부서짐(내구도 26/88)' },
    'M-b': { last_ended: { text: '상자에서 꺼내기 CopperOre 22개', ago_s: 109 }, experience: { recent: ['방금 take:CopperOre×22(완료, 0분)'] } },
    'M-c': { chests: ['InventoryChest (3,4) 2.0칸: CopperOre 5'], inventory_actions: { chest_ids: [{ id: 'chest:3,4', desc: 'InventoryChest, 안 열어 봄' }] } },
    'M-d': { last_ended: { text: 'gather Wood 1', ago_s: 3 }, why_ended: '막힘 · 방금 — 나무 없음', experience: { recent: ['방금 gather:Wood×1(LLM) → 완료, 3초'] } },
    'M-e': { last_ended: { text: 'store base', ago_s: 2 }, why_ended: '완료 · 방금 — 끝', plan: { stopped: { at: 'store base', why: '붙잡힘 — 막힘(상자 가득)' } } },
    'M-k': { me: { hp: '50/100' }, experience: { now: '최대 체력 120' } },
    'M-f': { cook: { ingredients: 'HeartBerry 4' }, me: { bag: { HeartBerry: 1 } } },
    'M-g': { host: { name: '1', distance: 10 }, visible_players: [{ name: 'Luminous', role: 'host', distance: 4 }] },
    'M-h': { farm: { seeds: 'HeartBerrySeed 5' }, me: { bag: { HeartBerrySeed: 2 } } },
    'M-i': { report_slim: true, farm: { water_known: 9 }, places: ['water:1,2'], places_more: { water: 1 } },
  };
  for (const k of kinds) {
    assert.ok(SYNTHETIC[k.id], `missing synthetic positive report for conflict kind '${k.id}'`);
    const meas = measure(parsePrompt(prompt(SYNTHETIC[k.id])));
    const matched = (meas[k.fact] || []).some((entry) => entry.conflict && kindOf(k.fact, entry, kinds) === k.id);
    assert.ok(matched, `synthetic positive for '${k.id}' did not match kindOf`);
    const run = mkTemp(`pc-kind-${k.id}-`);
    fs.mkdirSync(path.join(run, 'prompts', 's1'), { recursive: true });
    fs.writeFileSync(path.join(run, 'prompts', 's1', 'old.txt'), prompt({ me: { hp: '100/100' } }));
    fs.writeFileSync(path.join(run, 'prompts', 's1', 'new.txt'), prompt(SYNTHETIC[k.id]));
    const m = metrics({ run, stage: k.stage, allowUnmeasured: true });
    assert.equal(m.rule.b, 'fail', `synthetic positive for '${k.id}' at stage ${k.stage} must fail rule.b`);

    // Single-run metricsSingle must also fail rule.b (and rule.conflicts[k.fact] when configured) with ok === false
    const singleDir = mkTemp(`pc-single-kind-${k.id}-`);
    fs.writeFileSync(path.join(singleDir, '01.txt'), prompt(SYNTHETIC[k.id]));
    const ms = metricsSingle({ promptsDir: singleDir, stage: k.stage, allowUnmeasured: true });
    assert.match(ms.rule.b, /^fail/, `metricsSingle for '${k.id}' at stage ${k.stage} must fail rule.b`);
    if (rules[String(k.stage)]?.conflicts?.[k.fact]) {
      assert.match(ms.rule.conflicts[k.fact], /^fail/, `metricsSingle for '${k.id}' must fail rule.conflicts['${k.fact}']`);
    }
    assert.equal(ms.ok, false, `metricsSingle for '${k.id}' must have ok === false`);
  }

  // farm.work has no conflict kind, so verify its single-run failure path via rule.conflicts['farm.work']
  const farmWorkDir = mkTemp('pc-single-farmwork-');
  fs.writeFileSync(path.join(farmWorkDir, '01.txt'), prompt({ farm: { plots: 10, in_view: 10, empty: 0, growing: 2, dry: 5, ripe: 0 } }));
  const msFw = metricsSingle({ promptsDir: farmWorkDir, stage: '6c', allowUnmeasured: true });
  assert.match(msFw.rule.conflicts['farm.work'], /^fail/);
  assert.equal(msFw.ok, false);

  // Active kinds must produce >= 1 valued finding at every listed place across real 6a/6b/6c live fixtures
  const fixtures = JSON.parse(fs.readFileSync(new URL('./fixtures/live-reports-6abc.json', import.meta.url), 'utf8'));
  assert.ok(fixtures.length >= 6);
  const measuredFixtures = fixtures.map((fx) => ({ ...fx, meas: measure(parsePrompt(prompt(fx.report))) }));
  for (const k of kinds.filter((x) => !x.regression_only)) {
    for (const p of k.places) {
      const produced = measuredFixtures.some(({ meas }) => (meas[k.fact] || []).some((entry) => entry.list.some((o) => !o.history && o.value != null && placeMatches(o.place, p))));
      assert.ok(produced, `active kind '${k.id}' place '${p}' produced 0 valued findings on live 6a/6b/6c fixtures`);
    }
  }

  // Normal live fixtures must have 0 conflicts on every newly added/enhanced fact extractor
  const NEW_FACTS = ['ended.which', 'smelt.stock', 'cook.ingredients', 'station.known', 'host.dist', 'farm.seeds', 'farm.water', 'farm.work', 'hp.max'];
  for (const fx of measuredFixtures) {
    for (const fid of NEW_FACTS) {
      const bad = (fx.meas[fid] || []).filter((entry) => entry.conflict);
      assert.deepEqual(bad, [], `unexpected conflict in live fixture ${fx.stage}:${fx.file} for ${fid}`);
    }
  }

  // Stage coverage: non-stage-1 a in (down,not_up) has >= 1 FACTS extractor; b in (zero_or_down,down) has >= 1 active conflict kind
  const CORE_4ZONE_FACTS = ['goal.current', 'ended.when', 'ended.which', 'gear.durability', 'hp.now', 'host.dist', 'events.line', 'obs.lower_leak', 'events.replan_noise'];
  const CORE_4ZONE_KINDS = ['M-a', 'M-b', 'M-c', 'M-d', 'M-f', 'M-g', 'M-h', 'M-i', 'M-k'];
  for (const [stage, entry] of Object.entries(rules).filter(([k]) => /^(?:\d+[a-z]?|4zone)$/.test(k))) {
    const allStages = stage === '4zone';
    if (stage !== '1' && (entry.a === 'down' || entry.a === 'not_up')) {
      assert.ok(
        allStages
          ? CORE_4ZONE_FACTS.every((fid) => FACTS.some((f) => f.id === fid))
          : FACTS.some((f) => String(f.stage) === stage),
        `stage ${stage} has a=${entry.a} but is missing required FACTS extractors`,
      );
    }
    if (entry.b === 'zero_or_down' || entry.b === 'down') {
      assert.ok(
        allStages
          ? CORE_4ZONE_KINDS.every((kid) => kinds.some((k) => k.id === kid && !k.regression_only))
          : kinds.some((k) => !k.regression_only && String(k.stage) === stage),
        `stage ${stage} has b=${entry.b} but is missing required active conflict kinds`,
      );
    }
  }
});

test('stage 8b rule: paired & single metrics catch 1-line noise leak, deleted allowed obs, deleted normal event, and unobserved scene without false not_measured on clean 0-noise', () => {
  const rules = loadStageRules();
  const r8b = rules['8b'];
  assert.ok(r8b, 'stage 8b rule must exist');
  assert.equal(r8b.a, 'down');
  assert.equal(r8b.b, 'record');
  assert.equal(r8b.c, 'down');
  assert.equal(r8b.d, 'down');
  assert.equal(r8b.e, 'not_up');
  assert.deepEqual(r8b.g, []);
  assert.equal(r8b.conflicts['ended.which'], 'zero_or_down');
  assert.equal(r8b.conflicts['events.noise'], 'zero');

  const oldRep1 = {
    goal_now: { text: '탐험' },
    events: [
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 2] 통로 탐색: 갈래 2개)',
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 3] 통로 탐색: 막다른 길)',
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 0] 목표 조건 관측: 요청 수량 확보 (5/5))',
      '계획 2단계를 모두 끝냄',
    ],
  };
  const oldRep2 = {
    goal_now: { text: '탐험' },
    events: [
      '실행 관측([현재 목표 탐험, 목표 세대 2, 실행 1] 묶음 채집: 대기 조건 재관측)',
      '실행 관측([현재 목표 탐험, 목표 세대 2, 실행 0] 새 탐색 후보 없음. 경계 없음)',
    ],
  };
  const newClean1 = {
    goal_now: { text: '탐험' },
    events: [
      '실행 관측(목표 조건 관측: 요청 수량 확보 (5/5))',
      '계획 2단계를 모두 끝냄',
    ],
  };
  const newClean2 = {
    goal_now: { text: '탐험' },
    events: [
      '실행 관측(새 탐색 후보 없음. 경계 없음)',
    ],
  };

  // 1) Paired clean pass: noise 5 -> 0, allowed obs preserved, non-exec event preserved
  const runPass = mkTemp('pc-stage8b-pass-');
  for (const [id, o, n] of [['s1', oldRep1, newClean1], ['s2', oldRep2, newClean2]]) {
    fs.mkdirSync(path.join(runPass, 'prompts', id), { recursive: true });
    fs.writeFileSync(path.join(runPass, 'prompts', id, 'old.txt'), prompt(o));
    fs.writeFileSync(path.join(runPass, 'prompts', id, 'new.txt'), prompt(n));
  }
  const mPass = metrics({ run: runPass, stage: '8b', allowUnmeasured: true });
  assert.equal(mPass.old.dup_stage, 5);
  assert.equal(mPass.new.dup_stage, 0);
  assert.equal(mPass.rule.a, 'pass');
  assert.equal(mPass.rule.coverage, 'pass');
  assert.equal(mPass.rule.conflicts['events.noise'], 'pass (2 → 0)');
  assert.equal(mPass.events_8b.old.noise, 5);
  assert.equal(mPass.events_8b.new.noise, 0);
  assert.equal(mPass.events_8b.new.obs_allowed, 2);
  assert.equal(mPass.events_8b.new.other_events, 1);
  assert.equal(mPass.ok, true, JSON.stringify(mPass.failed_rules));

  // 2) Paired 1-line noise leak MUST FAIL even though total noise dropped (5 -> 1)
  const runLeak = mkTemp('pc-stage8b-leak-');
  const newLeak2 = { ...newClean2, events: [...newClean2.events, '실행 관측(통로 탐색: 순환 감지)'] };
  for (const [id, o, n] of [['s1', oldRep1, newClean1], ['s2', oldRep2, newLeak2]]) {
    fs.mkdirSync(path.join(runLeak, 'prompts', id), { recursive: true });
    fs.writeFileSync(path.join(runLeak, 'prompts', id, 'old.txt'), prompt(o));
    fs.writeFileSync(path.join(runLeak, 'prompts', id, 'new.txt'), prompt(n));
  }
  const mLeak = metrics({ run: runLeak, stage: '8b', allowUnmeasured: true });
  assert.equal(mLeak.rule.a, 'pass', 'dup_stage dropped 5 -> 1');
  assert.match(mLeak.rule.conflicts['events.noise'], /^fail \(2 → 1\)/);
  assert.equal(mLeak.ok, false, '1 leaked blocked line must fail ok even when dup dropped');

  // 3) Paired allowed obs all-deleted MUST FAIL coverage
  const runDropAllowed = mkTemp('pc-stage8b-drop-allowed-');
  fs.mkdirSync(path.join(runDropAllowed, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runDropAllowed, 'prompts', 's1', 'old.txt'), prompt(oldRep1));
  fs.writeFileSync(path.join(runDropAllowed, 'prompts', 's1', 'new.txt'), prompt({ goal_now: { text: '탐험' }, events: ['계획 2단계를 모두 끝냄'] }));
  const mDropAllowed = metrics({ run: runDropAllowed, stage: '8b', allowUnmeasured: true });
  assert.equal(mDropAllowed.rule.coverage, 'fail');
  assert.ok(mDropAllowed.lost.some((x) => x.lost.startsWith('events.obs_allowed/')));
  assert.equal(mDropAllowed.ok, false);

  // 4) Single-run metricsSingle: clean 0-noise with allowed obs > 0 passes (NO false not_measured!)
  const singleClean = mkTemp('pc-8b-single-clean-');
  fs.writeFileSync(path.join(singleClean, '01.txt'), prompt(newClean1));
  const msClean = metricsSingle({
    promptsDir: singleClean,
    stage: '8b',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: LIST_HASH, stage: '8b', scenes: 1, dup_stage: 5 },
  });
  assert.equal(msClean.rule.stage_facts, 'pass (1)');
  assert.equal(msClean.rule.conflicts['events.noise'], 'pass (0)');
  assert.equal(msClean.events_8b.noise, 0);
  assert.equal(msClean.events_8b.obs_allowed, 1);
  assert.equal(msClean.events_8b.other_events, 1);
  assert.equal(msClean.ok, true, JSON.stringify(msClean.failed_rules));

  // 5) Single-run metricsSingle: 1-line noise leak fails even against huge old baseline
  const singleLeak = mkTemp('pc-8b-single-leak-');
  fs.writeFileSync(path.join(singleLeak, '01.txt'), prompt({
    goal_now: { text: '탐험' },
    events: ['실행 관측(목표 조건 관측: 요청 수량 확보 (5/5))', '실행 관측(통로 탐색: 갈래 2개)'],
  }));
  const msLeak = metricsSingle({
    promptsDir: singleLeak,
    stage: '8b',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: LIST_HASH, stage: '8b', scenes: 1, dup_stage: 50 },
  });
  assert.match(msLeak.rule.conflicts['events.noise'], /^fail \(1\)/);
  assert.equal(msLeak.ok, false);

  // 6) Single-run metricsSingle: scene never occurred (0 allowed obs, 0 noise) -> not measured (distinct from pass)
  const singleUnobs = mkTemp('pc-8b-single-unobs-');
  fs.writeFileSync(path.join(singleUnobs, '01.txt'), prompt({ goal_now: { text: '탐험' }, events: ['계획 2단계를 모두 끝냄'] }));
  const msUnobs = metricsSingle({
    promptsDir: singleUnobs,
    stage: '8b',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: LIST_HASH, stage: '8b', scenes: 1, dup_stage: 5 },
  });
  assert.equal(msUnobs.rule.stage_facts, 'not measured');
  assert.equal(msUnobs.rule.events_8b.occurred, 'not measured');
  assert.equal(msUnobs.ok, false);

  // 7) Paired unobserved (old had only blocked lines, new has 0 allowed obs) MUST FAIL rule.events_8b.occurred
  const runUnobsPair = mkTemp('pc-stage8b-unobs-pair-');
  fs.mkdirSync(path.join(runUnobsPair, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runUnobsPair, 'prompts', 's1', 'old.txt'), prompt({ goal_now: { text: '탐험' }, events: ['실행 관측(통로 탐색: 갈래 2개)', '계획 2단계를 모두 끝냄'] }));
  fs.writeFileSync(path.join(runUnobsPair, 'prompts', 's1', 'new.txt'), prompt({ goal_now: { text: '탐험' }, events: ['계획 2단계를 모두 끝냄'] }));
  const mUnobsPair = metrics({ run: runUnobsPair, stage: '8b', allowUnmeasured: true });
  assert.match(mUnobsPair.rule.events_8b.occurred, /^fail \(unobserved/);
  assert.equal(mUnobsPair.ok, false);

  // 8) Paired duplicate-allowed loss (2 identical allowed lines reduced to 1 while dropping blocked) MUST FAIL
  const runDupLost = mkTemp('pc-stage8b-duplost-');
  fs.mkdirSync(path.join(runDupLost, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runDupLost, 'prompts', 's1', 'old.txt'), prompt({
    goal_now: { text: '탐험' },
    events: [
      '실행 관측(통로 탐색: 갈래 2개)',
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 0] 목표 조건 관측: 완료)',
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 1] 목표 조건 관측: 완료)',
    ],
  }));
  fs.writeFileSync(path.join(runDupLost, 'prompts', 's1', 'new.txt'), prompt({
    goal_now: { text: '탐험' },
    events: ['실행 관측(목표 조건 관측: 완료)'],
  }));
  const mDupLost = metrics({ run: runDupLost, stage: '8b', allowUnmeasured: true });
  assert.match(mDupLost.rule.events_8b.allowed_preserved, /^fail \(s1:duplicate_lost\)/);
  assert.equal(mDupLost.rule.coverage, 'fail');
  assert.equal(mDupLost.ok, false);

  // 9) Paired allowed order swap ([A, B] -> [B, A]) MUST FAIL
  const runOrder = mkTemp('pc-stage8b-order-');
  fs.mkdirSync(path.join(runOrder, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runOrder, 'prompts', 's1', 'old.txt'), prompt({
    goal_now: { text: '탐험' },
    events: [
      '실행 관측(통로 탐색: 갈래 2개)',
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 0] 목표 조건 관측: A)',
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 0] 새 탐색 후보 없음. B)',
    ],
  }));
  fs.writeFileSync(path.join(runOrder, 'prompts', 's1', 'new.txt'), prompt({
    goal_now: { text: '탐험' },
    events: [
      '실행 관측(새 탐색 후보 없음. B)',
      '실행 관측(목표 조건 관측: A)',
    ],
  }));
  const mOrder = metrics({ run: runOrder, stage: '8b', allowUnmeasured: true });
  assert.match(mOrder.rule.events_8b.allowed_preserved, /^fail \(s1:order\)/);
  assert.equal(mOrder.rule.coverage, 'fail');
  assert.equal(mOrder.ok, false);

  // 10) Malformed unclosed "실행 관측(" line fails BOTH paired and single metrics as malformed noise
  const runMalformed = mkTemp('pc-stage8b-malformed-');
  fs.mkdirSync(path.join(runMalformed, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runMalformed, 'prompts', 's1', 'old.txt'), prompt(oldRep1));
  fs.writeFileSync(path.join(runMalformed, 'prompts', 's1', 'new.txt'), prompt({
    goal_now: { text: '탐험' },
    events: ['실행 관측(목표 조건 관측: 요청 수량 확보 (5/5))', '실행 관측(통로 탐색', '계획 2단계를 모두 끝냄'],
  }));
  const mMalformed = metrics({ run: runMalformed, stage: '8b', allowUnmeasured: true });
  assert.equal(mMalformed.events_8b.new.malformed, 1);
  assert.match(mMalformed.rule.events_8b.noise_zero, /malformed=1/);
  assert.match(mMalformed.rule.conflicts['events.noise'], /^fail /);
  assert.equal(mMalformed.ok, false);

  const singleMalformed = mkTemp('pc-8b-single-malformed-');
  fs.writeFileSync(path.join(singleMalformed, '01.txt'), prompt({
    goal_now: { text: '탐험' },
    events: ['실행 관측(목표 조건 관측: 요청 수량 확보 (5/5))', '실행 관측(통로 탐색'],
  }));
  const msMalformed = metricsSingle({
    promptsDir: singleMalformed,
    stage: '8b',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: LIST_HASH, stage: '8b', scenes: 1, dup_stage: 50 },
  });
  assert.equal(msMalformed.events_8b.malformed, 1);
  assert.match(msMalformed.rule.events_8b.noise_zero, /malformed=1/);
  assert.match(msMalformed.rule.conflicts['events.noise'], /^fail \(1\)/);
  assert.equal(msMalformed.ok, false);
});

test('stage 8b rebuildScene: different events_facts_old vs events_facts produce different old/new selection outputs', async () => {
  const run = mkTemp('pc-stage8b-rebuild-');
  const t = await loadTree(REPO, null);
  const sc = makeRebuildScene({
    report: {
      wake: { trigger: 'periodic' },
      timeline: [{ kind: 'chat', id: 1, ago_s: 5, who: 'Dummy', text: 'raw' }],
      state: {
        work: { goal_now: { text: '없음', by: 'none' } },
        body: { me: { hp: '100/100', hunger: 80 } },
        world: { host: { in_world: true, distance: 5 } },
      },
      recent: {},
    },
    world_facts: worldFacts({ v: 5, food: { hunger: 80 } }),
    body: {
      events_facts_old: { v: 2, chat: [{ id: 1, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '안녕' }] },
      events_facts: { v: 2, chat: [{ id: 1, from: 'ChatGPT', from_real: true, host: false, is_me: false, to_me: false, text: '구리 캘게' }] },
    },
  });
  const seenEf = [];
  const spyT = { ...t, asm: { assemble: (o, si) => { seenEf.push(si.eventsFacts); return t.asm.assemble(o, si); } } };
  const rOld = await rebuildScene(spyT, run, 's1', sc, 'old');
  const rNew = await rebuildScene(spyT, run, 's1', sc, 'new');
  assert.ok(rOld.brief.includes('- 동료 AI의 말은') && Array.isArray(rOld.chunks) && !rOld.chunks.includes('b.r.mates'), `expected b.r.mates fixed in old brief, got ${JSON.stringify(rOld.chunks)}`);
  assert.ok(rNew.brief.includes('- 동료 AI의 말은') && Array.isArray(rNew.chunks) && !rNew.chunks.includes('b.r.mates'), `expected b.r.mates fixed in new brief, got ${JSON.stringify(rNew.chunks)}`);
  const { dropRules } = await import('../../ai-bridge/select-brief.mjs');
  assert.ok(dropRules(sc.body.report, { eventsFacts: seenEf[0] }).has('b.r.mates'), 'old events_facts_old (host only) drops b.r.mates in dropRules');
  assert.ok(!dropRules(sc.body.report, { eventsFacts: seenEf[1] }).has('b.r.mates'), 'new events_facts (mate chat) keeps b.r.mates in dropRules');
  assert.match(rOld.turn, /"name":"Luminous"/, 'old events_facts_old host line must populate host.name');
  assert.doesNotMatch(rNew.turn, /"name":"Luminous"/, 'new events_facts has no host line');
});

test('stage 8c rule: all 11 legacy patterns detected, clean new phrases pass with structured_8c > 0, and 1-line residual / deletion / item-count mutation / order swap all fail', () => {
  const rules = loadStageRules();
  const r8c = rules['8c'];
  assert.ok(r8c, 'stage 8c rule must exist');
  assert.equal(r8c.a, 'not_up');
  assert.equal(r8c.b, 'record');
  assert.equal(r8c.c, 'down');
  assert.equal(r8c.d, 'not_up');
  assert.equal(r8c.e, 'not_up');
  assert.deepEqual(r8c.g, []);
  assert.equal(r8c.conflicts['ended.which'], 'zero_or_down');
  assert.equal(r8c.conflicts['events.noise'], 'zero');
  assert.equal(r8c.conflicts['events.legacy_prefix'], 'zero');

  // 1) All 11 legacy patterns (7 removed prefixes + F1~F4) individually detected as events.legacy_prefix
  const legacyCases = [
    ['share_deposit:', 'share_deposit: [광물] 상자 가득 — CopperOre는 chest:1,2(여분 상자)에 넣음', '[광물] 상자 가득 — CopperOre는 chest:1,2(여분 상자)에 넣음'],
    ['share_pickup:', 'share_pickup: 상자에서 내 몫 CopperBar 5개 중 3개만 있었음(나머지는 공용으로 풂)', '상자에서 내 몫 CopperBar 5개 중 3개만 있었음(나머지는 공용으로 풂)'],
    ['share_place:', 'share_place: place InventoryChest 건너뜀 — 넣을 것 없음. 가방의 InventoryChest는 그대로 둠', 'place InventoryChest 건너뜀 — 넣을 것 없음. 가방의 InventoryChest는 그대로 둠'],
    ['share_craft:', 'share_craft: 호스트 요청 — InventoryChest 1개 만듦 — 빈 상자 없고 기지 상자가 모두 가득(CopperOre)', '호스트 요청 — InventoryChest 1개 만듦 — 빈 상자 없고 기지 상자가 모두 가득(CopperOre)'],
    ['basewiden_store:', 'basewiden_store: 캔 블록 DirtWall 10개를 넣을 상자가 없어 가방에 둠', '캔 블록 DirtWall 10개를 넣을 상자가 없어 가방에 둠'],
    ['blockkeep:', 'blockkeep: 메우기 블록 50→200 채움(DirtWall 150개, 상자 1,2)', '메우기 블록 50→200 채움(DirtWall 150개, 상자 1,2)'],
    ['smelt_take_empty:', 'smelt_take_empty: smelt CopperBar 5 빈손 꺼내기 — 완료 아님. 뒤 단계 재료는 가방·근처 상자로 충분해 넘어감', 'smelt CopperBar 5 빈손 꺼내기 — 완료 아님. 뒤 단계 재료는 가방·근처 상자로 충분해 넘어감'],
    ['F1', "계획 3단계 'smelt CopperBar 5'가 1단계 넣기와 2단계 꺼내기 사이에 같은 시설 넣기로 또 있어 꺼내기 기다림이 늘 수 있음(새 어림은 사건 글로)", "계획 3단계 'smelt CopperBar 5'가 1단계 넣기와 2단계 꺼내기 사이에 같은 시설 넣기로 또 있어 꺼내기 기다림이 늘 수 있음(기다림이 늘면 다시 알림)"],
    ['F2', '보스 SlimeBoss: 맞서지 않고 물러남(why=boss-flee)', '보스 SlimeBoss: 맞서지 않고 물러남'],
    ['F3', "계획 1/2단계 'craft CopperSword 1'이(가) 재료가 모자라 막힘. 위쪽 답을 기다리는 동안 모자란 원료 CopperOre 5개를 직접 캐러 감(손 규칙 K3: 보이는 CopperOre (3,4), 최대 45초). 끝나도 막힌 단계는 다시 하지 않고 답을 기다림", "계획 1/2단계 'craft CopperSword 1'이(가) 재료가 모자라 막힘. 위쪽 답을 기다리는 동안 모자란 원료 CopperOre 5개를 직접 캐러 감(기다리는 중 채집: 보이는 CopperOre (3,4), 최대 45초). 끝나도 막힌 단계는 다시 하지 않고 답을 기다림"],
    ['F4', '위쪽 답(보고 #12)의 앞 단계 중 그 보고 뒤에 코드가 이미 한 것은 건너뜀: gather CopperOre 5(K3 채집이 이미 CopperOre 5개를 캠)', '위쪽 답(보고 #12)의 앞 단계 중 그 보고 뒤에 코드가 이미 한 것은 건너뜀: gather CopperOre 5(기다리는 중 채집으로 이미 CopperOre 5개를 캠)'],
  ];

  for (const [tag, oldLine, newLine] of legacyCases) {
    const hits = findLegacy8cHits(oldLine);
    assert.ok(hits.some((h) => h.tag === tag), `legacy case ${tag} must be detected by findLegacy8cHits`);
    assert.equal(normalizeEvent8c(oldLine), newLine, `normalizeEvent8c must map ${tag} cleanly`);
    assert.equal(findLegacy8cHits(newLine).length, 0, `new line for ${tag} must have 0 legacy hits`);
    assert.equal(isStructured8cEvent(newLine), true, `new line for ${tag} must match positive structured_8c`);

    const mOld = measure(parsePrompt(prompt({ events: [oldLine] })));
    assert.equal(mOld['events.legacy_prefix'].length, 1, `${tag} old line must hit events.legacy_prefix`);
    assert.equal(mOld['events.legacy_prefix'][0].conflict, true, `${tag} old line must raise events.legacy_prefix conflict`);

    const mNew = measure(parsePrompt(prompt({ events: [newLine] })));
    assert.deepEqual(mNew['events.legacy_prefix'], [], `${tag} new line must have 0 events.legacy_prefix`);
    assert.equal(mNew['events.structured_8c'].length, 1, `${tag} new line must count positively in events.structured_8c`);
  }

  // 2) Kept 6 prefixes vs changed 11 new lines: kept separated from changed; combined passes with events.legacy_prefix === 0 and changed_clean > 0
  const keptLines = [
    'stash: 계획이 거절되어 지정도 받지 않음',
    'lock: CopperPickaxe 적용 안 됨(장비는 gear로 정함)',
    'gear: CopperSword 가방 칸 2 → [안 씀] chest:1,2 넣음',
    'store: 아직 안 넣음 — 넣을 상자 없음',
    'tidy: Wood 3 → [재료] chest:1,2',
    'unused: CopperHelm 상자 칸 4 표시 지움 — 그 칸에도 같은 상자 다른 칸에도 없음',
  ];
  for (const kl of keptLines) {
    assert.equal(isKeptPrefix8cEvent(kl), true, `kept prefix line must match isKeptPrefix8cEvent: ${kl}`);
    assert.equal(isStructured8cEvent(kl), false, `kept prefix line must NOT count as changed structured_8c: ${kl}`);
  }
  const oldAll = { events: [...keptLines, ...legacyCases.map((x) => x[1]), '계획 2단계를 모두 끝냄'] };
  const newAll = { events: [...keptLines, ...legacyCases.map((x) => x[2]), '계획 2단계를 모두 끝냄'] };

  const sumNew = summarizeEvents8c(newAll);
  assert.equal(sumNew.legacy_lines, 0);
  assert.equal(sumNew.kept_prefix, keptLines.length);
  assert.equal(sumNew.changed_clean, legacyCases.length);
  assert.equal(sumNew.structured_clean, legacyCases.length);

  // Paired clean metrics pass
  const runPass = mkTemp('pc-stage8c-pass-');
  fs.mkdirSync(path.join(runPass, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runPass, 'prompts', 's1', 'old.txt'), prompt(oldAll));
  fs.writeFileSync(path.join(runPass, 'prompts', 's1', 'new.txt'), prompt(newAll));
  const mPass = metrics({ run: runPass, stage: '8c', allowUnmeasured: true });
  assert.equal(mPass.rule.a, 'pass');
  assert.equal(mPass.rule.coverage, 'pass');
  assert.equal(mPass.rule.conflicts['events.legacy_prefix'], 'pass (1 → 0)');
  assert.equal(mPass.events_8c.new.legacy_lines, 0);
  assert.equal(mPass.events_8c.new.kept_prefix, keptLines.length);
  assert.equal(mPass.events_8c.new.changed_clean, legacyCases.length);
  assert.equal(mPass.rule.events_8c.occurred, `pass (${legacyCases.length})`);
  assert.equal(mPass.ok, true, JSON.stringify(mPass.failed_rules));

  // Single-run clean metricsSingle passes when >= 1 changed 8c event and legacy_prefix === 0
  const singleClean = mkTemp('pc-8c-single-clean-');
  fs.writeFileSync(path.join(singleClean, '01.txt'), prompt(newAll));
  const msClean = metricsSingle({
    promptsDir: singleClean,
    stage: '8c',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: LIST_HASH, stage: '8c', scenes: 1, dup_stage: 11 },
  });
  assert.equal(msClean.rule.stage_facts, `pass (${legacyCases.length})`);
  assert.equal(msClean.rule.conflicts['events.legacy_prefix'], 'pass (0)');
  assert.equal(msClean.rule.events_8c.occurred, `pass (${legacyCases.length})`);
  assert.equal(msClean.rule.events_8c.legacy_zero, 'pass (0)');
  assert.equal(msClean.events_8c.kept_prefix, keptLines.length);
  assert.equal(msClean.events_8c.changed_clean, legacyCases.length);
  assert.equal(msClean.ok, true, JSON.stringify(msClean.failed_rules));

  // 2b) Kept prefixes only (stash:/tidy: etc., 0 changed 8c events) MUST fail events_8c.occurred and ok === false
  const keptOnly = { events: [...keptLines, '계획 2단계를 모두 끝냄'] };
  const singleKeptOnly = mkTemp('pc-8c-single-kept-only-');
  fs.writeFileSync(path.join(singleKeptOnly, '01.txt'), prompt(keptOnly));
  const msKeptOnly = metricsSingle({
    promptsDir: singleKeptOnly,
    stage: '8c',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: LIST_HASH, stage: '8c', scenes: 1, dup_stage: 11 },
    allowUnmeasured: true,
  });
  assert.equal(msKeptOnly.events_8c.kept_prefix, keptLines.length);
  assert.equal(msKeptOnly.events_8c.changed_clean, 0);
  assert.match(msKeptOnly.rule.events_8c.occurred, /^fail \(unobserved: 0 changed 8c events, kept_prefix=6\)/);
  assert.equal(msKeptOnly.ok, false);

  const runKeptOnly = mkTemp('pc-stage8c-kept-only-');
  fs.mkdirSync(path.join(runKeptOnly, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runKeptOnly, 'prompts', 's1', 'old.txt'), prompt(keptOnly));
  fs.writeFileSync(path.join(runKeptOnly, 'prompts', 's1', 'new.txt'), prompt(keptOnly));
  const mKeptOnly = metrics({ run: runKeptOnly, stage: '8c', allowUnmeasured: true });
  assert.match(mKeptOnly.rule.events_8c.occurred, /^fail \(unobserved: 0 changed 8c events, kept_prefix=6\)/);
  assert.equal(mKeptOnly.ok, false);

  // 2c) Zero positive 8c events (neither kept nor changed) MUST fail events_8c.occurred and ok === false
  const zeroPos = { events: ['계획 2단계를 모두 끝냄'] };
  const singleZeroPos = mkTemp('pc-8c-single-zero-');
  fs.writeFileSync(path.join(singleZeroPos, '01.txt'), prompt(zeroPos));
  const msZeroPos = metricsSingle({
    promptsDir: singleZeroPos,
    stage: '8c',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: LIST_HASH, stage: '8c', scenes: 1, dup_stage: 11 },
    allowUnmeasured: true,
  });
  assert.equal(msZeroPos.events_8c.kept_prefix, 0);
  assert.equal(msZeroPos.events_8c.changed_clean, 0);
  assert.match(msZeroPos.rule.events_8c.occurred, /^fail \(unobserved: 0 changed 8c events\)/);
  assert.equal(msZeroPos.ok, false);

  const runZeroPos = mkTemp('pc-stage8c-zero-');
  fs.mkdirSync(path.join(runZeroPos, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runZeroPos, 'prompts', 's1', 'old.txt'), prompt(zeroPos));
  fs.writeFileSync(path.join(runZeroPos, 'prompts', 's1', 'new.txt'), prompt(zeroPos));
  const mZeroPos = metrics({ run: runZeroPos, stage: '8c', allowUnmeasured: true });
  assert.match(mZeroPos.rule.events_8c.occurred, /^fail \(unobserved: 0 changed 8c events\)/);
  assert.equal(mZeroPos.ok, false);

  // 3) firstreport 8c detects deletion of a normal event
  const deletedNormal = { events: newAll.events.slice(0, -1) };
  const dDeleted = diffReport8c(oldAll, deletedNormal);
  assert.equal(dDeleted.same, false, 'deleting a normal event must fail diffReport8c');
  assert.ok(dDeleted.outsideG.some((p) => p.startsWith('events')));

  // 4) metrics 8c (both paired and single) immediately fails when even 1 legacy prefix/phrase remains
  for (const [tag, residualLine] of [['share_deposit:', legacyCases[0][1]], ['F3', legacyCases[9][1]]]) {
    const newResidual = { events: [residualLine, ...keptLines] };
    const runRes = mkTemp('pc-stage8c-residual-');
    fs.mkdirSync(path.join(runRes, 'prompts', 's1'), { recursive: true });
    fs.writeFileSync(path.join(runRes, 'prompts', 's1', 'old.txt'), prompt(oldAll));
    fs.writeFileSync(path.join(runRes, 'prompts', 's1', 'new.txt'), prompt(newResidual));
    const mRes = metrics({ run: runRes, stage: '8c', allowUnmeasured: true });
    assert.match(mRes.rule.conflicts['events.legacy_prefix'], /^fail /, `paired metrics must fail on 1 residual ${tag}`);
    assert.match(mRes.rule.events_8c.legacy_zero, /^fail /, `paired events_8c.legacy_zero must fail on 1 residual ${tag}`);
    assert.equal(mRes.ok, false);

    const singleRes = mkTemp('pc-8c-single-res-');
    fs.writeFileSync(path.join(singleRes, '01.txt'), prompt(newResidual));
    const msRes = metricsSingle({
      promptsDir: singleRes,
      stage: '8c',
      rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
      baseline: { list_hash: LIST_HASH, stage: '8c', scenes: 1, dup_stage: 50 },
    });
    assert.match(msRes.rule.conflicts['events.legacy_prefix'], /^fail \(1\)/, `single metrics must fail on 1 residual ${tag}`);
    assert.match(msRes.rule.events_8c.legacy_zero, /^fail /);
    assert.equal(msRes.ok, false);
  }

  // 5) firstreport 8c detects item / quantity mutation
  const mutatedItem = structuredClone(newAll);
  mutatedItem.events[keptLines.length + 4] = '캔 블록 TinWall 10개를 넣을 상자가 없어 가방에 둠';
  assert.equal(diffReport8c(oldAll, mutatedItem).same, false, 'item mutation must fail diffReport8c');
  const mutatedCount = structuredClone(newAll);
  mutatedCount.events[keptLines.length + 4] = '캔 블록 DirtWall 11개를 넣을 상자가 없어 가방에 둠';
  assert.equal(diffReport8c(oldAll, mutatedCount).same, false, 'quantity mutation must fail diffReport8c');

  // 6) firstreport 8c detects event order swap
  const swapped = structuredClone(newAll);
  [swapped.events[0], swapped.events[1]] = [swapped.events[1], swapped.events[0]];
  const dSwapped = diffReport8c(oldAll, swapped);
  assert.equal(dSwapped.same, false, 'order swap must fail diffReport8c');
  assert.deepEqual(dSwapped.outsideG, ['events[0]', 'events[1]']);
});

test('stage 7a rule: enforces c not_up, d down, e not_up on real rereads shape and allows observation/craft_needed fields', () => {
  const rules = loadStageRules();
  const r7a = rules['7a'];
  assert.ok(r7a, 'stage 7a rule must exist');
  assert.equal(r7a.a, 'record');
  assert.equal(r7a.b, 'record');
  assert.equal(r7a.c, 'not_up');
  assert.equal(r7a.d, 'down');
  assert.equal(r7a.e, 'not_up');
  assert.deepEqual(r7a.g, [
    'expedition_observation',
    'life_observation',
    'goal_observation',
    'execution_observation',
    'maintenance_observation',
    'craft_needed',
  ]);
  assert.deepEqual(r7a.g_list, []);

  const run = mkTemp('pc-stage7a-rule-');
  fs.mkdirSync(path.join(run, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(run, 'prompts', 's1', 'old.txt'), prompt({ me: { hp: '100/100' }, expedition_observation: 'old', craft_needed: '' }));
  fs.writeFileSync(path.join(run, 'prompts', 's1', 'new.txt'), prompt({ me: { hp: '100/100' }, expedition_observation: { near: [] }, craft_needed: '' }));

  // Mirrors actual rereads.mjs counts shape for stage 7a: c.cells unchanged (17 -> 17), d.places reduced (24 -> 21), e.places unchanged (58 -> 58).
  const mkRereads = ({ cItemsNew = 2, cCellsNew = 17, dNew = 21, eNew = 58 } = {}) => ({
    old: { c: { items: 2, cells: 17 }, d: { places: 24 }, e: { places: 58, list: [], calls: 0 } },
    new: { c: { items: cItemsNew, cells: cCellsNew }, d: { places: dNew }, e: { places: eNew, list: [], calls: 0 } },
    sorted: { bridge: { ok: true }, cs: { ok: true } },
  });

  const mPass = metrics({ run, stage: '7a', rereads: mkRereads() });
  assert.equal(mPass.rule.a, 'record');
  assert.equal(mPass.rule.b, 'record');
  assert.equal(mPass.rule.c, 'pass');
  assert.equal(mPass.rule.d, 'pass');
  assert.equal(mPass.rule.e, 'pass');
  assert.equal(mPass.ok, true, JSON.stringify(mPass.failed_rules));

  const mCItemsFail = metrics({ run, stage: '7a', rereads: mkRereads({ cItemsNew: 3 }) });
  assert.equal(mCItemsFail.rule.c, 'fail');
  assert.equal(mCItemsFail.ok, false);

  const mCCellsFail = metrics({ run, stage: '7a', rereads: mkRereads({ cCellsNew: 18 }) });
  assert.equal(mCCellsFail.rule.c, 'fail');
  assert.equal(mCCellsFail.ok, false);

  const mDFail = metrics({ run, stage: '7a', rereads: mkRereads({ dNew: 24 }) });
  assert.equal(mDFail.rule.d, 'fail');
  assert.equal(mDFail.ok, false);

  const mEFail = metrics({ run, stage: '7a', rereads: mkRereads({ eNew: 59 }) });
  assert.equal(mEFail.rule.e, 'fail');
  assert.equal(mEFail.ok, false);
});

test('stage 7b rule: zero rules fail on 1 leak/noise hit in paired and single metrics; g_list and diffReport7b discriminate approved vs unapproved event changes', () => {
  const rules = loadStageRules();
  const r7b = rules['7b'];
  assert.ok(r7b, 'stage 7b rule must exist');
  assert.equal(r7b.a, 'record');
  assert.equal(r7b.b, 'record');
  assert.equal(r7b.c, 'down');
  assert.equal(r7b.d, 'not_up');
  assert.equal(r7b.e, 'not_up');
  assert.deepEqual(r7b.g, [
    'why_ended',
    'plan',
    'execution_observation',
    'life_observation',
    'goal_observation',
  ]);
  assert.equal(r7b.g_list.length, 1);
  assert.ok(r7b.g_list[0].includes('귀환:') && r7b.g_list[0].includes('무덤:'), '7b g_list must include 귀환: and 무덤:');
  assert.deepEqual(r7b.conflicts, {
    'obs.lower_leak': 'zero',
    'events.replan_noise': 'zero',
  });

  const mkRereads7b = ({ cItemsNew = 1, cCellsNew = 13, dNew = 21, eNew = 58 } = {}) => ({
    old: { c: { items: 2, cells: 17 }, d: { places: 21 }, e: { places: 58, list: [], calls: 0 } },
    new: { c: { items: cItemsNew, cells: cCellsNew }, d: { places: dNew }, e: { places: eNew, list: [], calls: 0 } },
    sorted: { bridge: { ok: true }, cs: { ok: true } },
  });

  // Clean 7b report passes both paired and single metrics.
  const cleanReport = {
    trigger: 'periodic',
    me: { hp: '100/100' },
    why_ended: '막힘 · 방금 — 제련소 빈손 꺼내기',
    execution_observation: '가방 정리: 현재 가방 빈 칸 0개; 다른 슬롯을 확인해야 함.',
    life_observation: '농사 · 일구기 결과(칸 상태가 바뀐 것으로 셈): 목표 요청 4칸 / 이번 실행이 시도한 4칸 / 일이 된 것으로 확인한 4칸 / 가방에 받은 것 0개 / 목표에 남은 0칸',
    events: [
      '실행 관측(명시 확보 조건으로 추가 몸 입력 보류: 원부탁#7 도달)',
      '원래 부탁 #3 완료 선언을 보류함. 운반 계획 llm:a#5. 미완료 남음. 새 계획은 실행되지 않았음 (거절).',
      '현장 이탈 선택 전에 미검토 자원 기회: TinOre@10,20; 관련 근거 TinOre=계획 품목; 위치 5,6. 재방문 이동이 필요해짐.',
      '가기: 지목 상자 (12,-8)로 갈 길 없음.',
      '호스트가 말함: 체력 85/100, 배고픔 64/100.',
    ],
  };

  const runClean = mkTemp('pc-stage7b-clean-');
  fs.mkdirSync(path.join(runClean, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runClean, 'prompts', 's1', 'old.txt'), prompt(cleanReport));
  fs.writeFileSync(path.join(runClean, 'prompts', 's1', 'new.txt'), prompt(cleanReport));
  const mClean = metrics({ run: runClean, stage: '7b', rereads: mkRereads7b() });
  assert.equal(mClean.ok, true, JSON.stringify(mClean.failed_rules));
  assert.equal(mClean.rule.conflicts['obs.lower_leak'], 'pass (0 → 0)');
  assert.equal(mClean.rule.conflicts['events.replan_noise'], 'pass (0 → 0)');

  const singleClean = mkTemp('pc-stage7b-single-clean-');
  fs.writeFileSync(path.join(singleClean, '01.txt'), prompt(cleanReport));
  const msClean = metricsSingle({
    promptsDir: singleClean,
    stage: '7b',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: LIST_HASH, stage: '7b', scenes: 1, dup_stage: 0 },
  });
  assert.equal(msClean.ok, true, JSON.stringify(msClean.failed_rules));
  assert.equal(msClean.rule.conflicts['obs.lower_leak'], 'pass (0)');
  assert.equal(msClean.rule.conflicts['events.replan_noise'], 'pass (0)');

  // Even 1 single lower leak or replan noise hit MUST fail both paired and single metrics
  const singleLeakCases = [
    ['obs.lower_leak', { ...cleanReport, execution_observation: '새 공간 출구 선택 필요. 출구 후보에 있음.' }],
    ['obs.lower_leak', { ...cleanReport, execution_observation: '실행 쪽(통로)에서 갈래 재선택' }],
    ['obs.lower_leak', { ...cleanReport, execution_observation: '주변 광석 발견 — 현재 선택 묶음에는 추가하지 않음' }],
    ['obs.lower_leak', { ...cleanReport, execution_observation: '명시 확보 조건으로 추가 몸 입력 보류: 상한 도달. 원래 목표는 유지하며 조정 판단.' }],
    ['obs.lower_leak', { ...cleanReport, execution_observation: '상한 도달. 원래 부탁과 남은 선택은 유지; 재계획 판단.' }],
    ['obs.lower_leak', { ...cleanReport, life_observation: '생활 목록 열림: 농사 > 일구기, 1쪽' }],
    ['obs.lower_leak', { ...cleanReport, life_observation: '진척 없이 실패해 프로그램이 생활 목록을 닫음. 목표 유지.' }],
    ['events.replan_noise', { ...cleanReport, events: ['원래 부탁 #3 완료 선언을 보류함, 목표 세대 5.'] }],
    ['events.replan_noise', { ...cleanReport, events: ['현장 이탈 선택 전에 미검토 자원 기회: TinOre@1,2. 재방문 이동이 필요해짐. 유효한 현장 행동은 계속 판단.'] }],
    ['events.replan_noise', { ...cleanReport, events: ['가기: 길 없음. 체력 85/100, 배고픔 64/100.'] }],
    ['events.replan_noise', { ...cleanReport, events: ['탐험: 길 없음. 체력 85/100.'] }],
    ['events.replan_noise', { ...cleanReport, events: ['지목 상자 접근: 길 없음. 체력 80/100.'] }],
    ['events.replan_noise', { ...cleanReport, events: ['농사 자리 접근: 길 없음. 체력 80/100.'] }],
    ['events.replan_noise', { ...cleanReport, events: ['smelt_take_empty 빈손 꺼내기'] }],
    ['events.replan_noise', { ...cleanReport, why_ended: '막힘 · 방금 — smelt_take_empty 빈손 꺼내기' }],
    ['events.replan_noise', { ...cleanReport, why_ended: '막힘 · 방금 — 지목 상자 접근: 길 없음. 체력 80/100, 배고픔 50/100.' }],
    ['events.replan_noise', { ...cleanReport, why_ended: '막힘 · 방금 — 농사 자리 접근: 길 없음. 체력 80/100, 배고픔 50/100.' }],
  ];

  for (let i = 0; i < singleLeakCases.length; i++) {
    const [expectedRule, badReport] = singleLeakCases[i];
    const mMeasured = measure(parsePrompt(prompt(badReport)));
    assert.ok(mMeasured[expectedRule]?.some((k) => k.conflict), `case ${i}: measure() must mark conflict on 1 hit for ${expectedRule}`);

    const runBad = mkTemp(`pc-stage7b-bad-${i}-`);
    fs.mkdirSync(path.join(runBad, 'prompts', 's1'), { recursive: true });
    fs.writeFileSync(path.join(runBad, 'prompts', 's1', 'old.txt'), prompt(cleanReport));
    fs.writeFileSync(path.join(runBad, 'prompts', 's1', 'new.txt'), prompt(badReport));
    const mBad = metrics({ run: runBad, stage: '7b', rereads: mkRereads7b() });
    assert.equal(mBad.ok, false, `case ${i}: paired metrics must fail on 1 hit for ${expectedRule}`);
    assert.match(mBad.rule.conflicts[expectedRule], /^fail \(0 → 1\)/, `case ${i}: ${mBad.rule.conflicts[expectedRule]}`);

    const singleBad = mkTemp(`pc-stage7b-sbad-${i}-`);
    fs.writeFileSync(path.join(singleBad, '01.txt'), prompt(badReport));
    const msBad = metricsSingle({
      promptsDir: singleBad,
      stage: '7b',
      rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
      baseline: { list_hash: LIST_HASH, stage: '7b', scenes: 1, dup_stage: 10 },
    });
    assert.equal(msBad.ok, false, `case ${i}: single metrics must fail on 1 hit for ${expectedRule}`);
    assert.match(msBad.rule.conflicts[expectedRule], /^fail \(1\)/, `case ${i}: ${msBad.rule.conflicts[expectedRule]}`);
  }

  // g_list + diffReport7b discrimination tests:
  // 1) approved body changes pass, 2) target event deletion fails, 3) target event swap fails,
  // 4) unrelated event swap fails, 5) same prefix (가기:/탐험:/귀환:/무덤:) with unapproved body change fails
  const oldEvReport = {
    events: [
      '계획 1/3단계 시작',
      '실행 관측(명시 확보 조건으로 추가 몸 입력 보류: 원부탁#7 도달. 원래 목표는 유지하며 가능한 다른 행동·상위 조건 조정을 판단.)',
      '원래 부탁 #3 완료 선언을 보류함, 목표 세대 5. 운반 계획 llm:a#1.',
      '현장 이탈 선택 전에 미검토 자원 기회: TinOre@1,2. 재방문 이동이 필요해짐. 유효한 현장 행동은 계속 판단.',
      '가기: 지목 상자 (12,-8)로 갈 길 없음. 체력 85/100, 배고픔 64/100. 스크립트는 기다림.',
      '탐험: 새로 본 칸 없음. 체력 90/100. 스크립트는 기다림.',
      '귀환: 기지 (0,0)로 갈 길 없음. 체력 70/100, 배고픔 40/100. 스크립트는 기다림.',
      '무덤: 내 무덤 (8,-3)으로 갈 길 없음. 체력 60/100. 스크립트는 기다림.',
      '계획 3단계를 모두 끝냄',
    ],
  };
  const newEvApproved = {
    events: [
      '계획 1/3단계 시작',
      '실행 관측(명시 확보 조건으로 추가 몸 입력 보류: 원부탁#7 도달)',
      '원래 부탁 #3 완료 선언을 보류함. 운반 계획 llm:a#1.',
      '현장 이탈 선택 전에 미검토 자원 기회: TinOre@1,2. 재방문 이동이 필요해짐.',
      '가기: 지목 상자 (12,-8)로 갈 길 없음. 스크립트는 기다림.',
      '탐험: 새로 본 칸 없음. 스크립트는 기다림.',
      '귀환: 기지 (0,0)로 갈 길 없음. 스크립트는 기다림.',
      '무덤: 내 무덤 (8,-3)으로 갈 길 없음. 스크립트는 기다림.',
      '계획 3단계를 모두 끝냄',
    ],
  };

  // (1) Approved body change passes
  const dApproved = diffReport7b(oldEvReport, newEvApproved);
  assert.equal(dApproved.same, true, JSON.stringify(dApproved.diffs));
  assert.deepEqual(dApproved.outsideG, []);
  const dGListApproved = diffReports(oldEvReport, newEvApproved, { g: ['events'], gList: parseGList(r7b.g_list) });
  assert.deepEqual(dGListApproved.outsideG, []);

  // (2) Target event deletion fails
  const deletedTarget = { events: newEvApproved.events.filter((x) => !x.startsWith('귀환:')) };
  const dDeleted = diffReport7b(oldEvReport, deletedTarget);
  assert.equal(dDeleted.same, false);
  assert.ok(dDeleted.outsideG.length > 0);

  // (3) Target events swapped fails
  const swappedTarget = structuredClone(newEvApproved);
  [swappedTarget.events[4], swappedTarget.events[6]] = [swappedTarget.events[6], swappedTarget.events[4]];
  const dSwappedTarget = diffReport7b(oldEvReport, swappedTarget);
  assert.equal(dSwappedTarget.same, false);
  assert.deepEqual(dSwappedTarget.outsideG, ['events[4]', 'events[6]']);

  // (4) Unrelated events swapped fails in both diffReport7b and g_list
  const swappedUnrelated = structuredClone(newEvApproved);
  [swappedUnrelated.events[0], swappedUnrelated.events[8]] = [swappedUnrelated.events[8], swappedUnrelated.events[0]];
  const dSwappedUnrelated = diffReport7b(oldEvReport, swappedUnrelated);
  assert.equal(dSwappedUnrelated.same, false);
  assert.deepEqual(dSwappedUnrelated.outsideG, ['events[0]', 'events[8]']);
  const dGListUnrelated = diffReports(oldEvReport, swappedUnrelated, { g: ['events'], gList: parseGList(r7b.g_list) });
  assert.ok(dGListUnrelated.outsideG.includes('events(rest)'), JSON.stringify(dGListUnrelated.outsideG));

  // (5) Same prefix (가기:/탐험:/귀환:/무덤:) with unapproved body change fails
  const mutatedBodies = [
    [4, '가기: 지목 상자 (99,99)로 갈 길 없음. 스크립트는 기다림.'],
    [5, '탐험: 다른 사유로 바뀜. 스크립트는 기다림.'],
    [6, '귀환: 전초기지 (5,5)로 갈 길 없음. 스크립트는 기다림.'],
    [7, '무덤: 내 무덤 (1,1)으로 갈 길 없음. 스크립트는 기다림.'],
  ];
  for (const [idx, line] of mutatedBodies) {
    const mutated = structuredClone(newEvApproved);
    mutated.events[idx] = line;
    const dMut = diffReport7b(oldEvReport, mutated);
    assert.equal(dMut.same, false, `mutating body at ${idx} must fail diffReport7b`);
    assert.deepEqual(dMut.outsideG, [`events[${idx}]`]);
  }
});

test('stage 9a rule: a/b record, c/e not_up, d down, empty g/g_list', () => {
  const rules = loadStageRules();
  const r9a = rules['9a'];
  assert.ok(r9a, 'stage 9a rule must exist');
  assert.equal(r9a.a, 'record');
  assert.equal(r9a.b, 'record');
  assert.equal(r9a.c, 'not_up');
  assert.equal(r9a.d, 'down');
  assert.equal(r9a.e, 'not_up');
  assert.deepEqual(r9a.g, []);
  assert.deepEqual(r9a.g_list, []);
});

test('E3 audit recognizes farm approach prefix in events and why_ended', () => {
  const e3Noise = PHRASE_CHECKS.find((c) => c.id === 'e3_replan_noise');
  const e3MoveHp = PHRASE_CHECKS.find((c) => c.id === 'e3_replan_move_hp');
  assert.ok(e3Noise && e3MoveHp);

  const cleanEventReport = { trigger: 'periodic', events: ['농사 자리 접근: 지정 일굴 칸 (20,5)까지 갈 길을 찾지 못함'] };
  assert.equal(e3Noise.eligible({ report: cleanEventReport }), true);
  assert.equal(e3Noise.match({ report: cleanEventReport }), false);
  assert.equal(e3MoveHp.eligible({ report: cleanEventReport }), true);
  assert.equal(e3MoveHp.match({ report: cleanEventReport }), false);

  const noisyEventReport = { trigger: 'periodic', events: ['농사 자리 접근: 길 없음. 체력 80/100.'] };
  assert.equal(e3MoveHp.eligible({ report: noisyEventReport }), true);
  assert.equal(e3MoveHp.match({ report: noisyEventReport }), true);

  const whyReport = { trigger: 'periodic', events: [], why_ended: '막힘 · 방금 — 농사 자리 접근: 길 없음. 체력 80/100.' };
  assert.equal(e3MoveHp.eligible({ report: whyReport }), true);
  assert.equal(e3MoveHp.match({ report: whyReport }), true);
});

test('stage 9b rule: a/b record, c/e not_up, d down, empty g/g_list', () => {
  const r = loadStageRules()['9b'];
  assert.ok(r, 'stage 9b rule must exist');
  assert.deepEqual(r, { a: 'record', b: 'record', c: 'not_up', d: 'down', e: 'not_up', g: [], g_list: [] });
});
