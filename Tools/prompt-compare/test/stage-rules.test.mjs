// stage-rules.test.mjs — schema and rule-word checks for every stage in stage-rules.json, plus stage 5's 0->0 check.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { FACTS, parsePrompt, measure } from '../facts.mjs';
import { loadStageRules, loadKinds, kindOf, placeMatches, judge, metrics, metricsSingle } from '../metrics.mjs';
import { loadTree, rebuildScene } from '../rebuild.mjs';
import { REPO } from '../fixture.mjs';

const REQUIRED = ['a', 'b', 'c', 'd', 'e'];
const RULE_WORDS = new Set(['down', 'not_up', 'zero_kept', 'zero_or_down', 'record', 'person']);
const ALLOWED_KEYS = new Set([
  'a', 'b', 'c', 'd', 'e',
  'g', 'g_list', 'overlaps', 'conflicts', 'facts_record', 'allow_lost', 'allow_add', 'except_b3',
]);
const FACT_IDS = new Set(FACTS.map((f) => f.id));

const isPlainObject = (v) => v != null && typeof v === 'object' && !Array.isArray(v);
const prompt = (report) => `===== BRIEF =====\n안내\n===== TURN =====\n이번 구간 보고(JSON):\n${JSON.stringify(report)}\n\n보고 번호 1, 목표 수정 번호 2.\n`;

test('stage-rules.json: every stage has valid a~e, allowed keys, and optional conflicts against facts.mjs', () => {
  const rules = loadStageRules();
  const stages = Object.entries(rules).filter(([k]) => /^\d+[a-z]?$/.test(k));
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

  const run = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-stage5-rule-'));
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

  const run = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-stage6a-rule-'));
  fs.mkdirSync(path.join(run, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(run, 'prompts', 's1', 'old.txt'), prompt({ me: { hunger: 68 }, hunger_note: '지금 68: 보통(효과 없음).' }));
  fs.writeFileSync(path.join(run, 'prompts', 's1', 'new.txt'), prompt({ me: { hunger: 68 }, hunger_note: '보통(효과 없음).' }));
  const m = metrics({ run, stage: '6a' });
  assert.equal(m.old.dup_stage, 1);
  assert.equal(m.new.dup_stage, 0);
  assert.equal(m.rule.a, 'pass');
  assert.equal(m.rule.b, 'pass');

  const t = await loadTree(REPO, null);
  const sc = {
    world: 'w', member: 'claude', name: 'Claude', report_id: 1, goal_rev: 1,
    select_in: { on: true, switches: { cut: true, facts: true, brief: true }, recall: false, links: {}, memoryIndex: false, memTime: false, hostName: '' },
    blocks: { index: '', searchNote: '', lasting: '', pf: '', front: '', failCarried: '' },
    body: {
      report: { trigger: 'periodic', me: { hp: '100/100', hunger: 68 }, host_order: null, host_orders_open: [], goal_now: { text: '없음' } },
      vitals_facts: { v: 1, unix: 1, hp: { now: 100, max: 100, tile: [0, 0] }, can_recover_grave: false, fights: [], last_fight_downs: 0, downs: [], losses: [], open_requests: [] },
      world_facts: { v: 3, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [] }, cook: { has_output: false }, food: { hunger: 68 }, farm: { has_work: false }, experience: { recent: [] } },
    },
  };
  const rebuilt = await rebuildScene(t, run, 's1', sc, 'new');
  assert.ok(Array.isArray(rebuilt.chunks) && !rebuilt.chunks.includes('b.do.cook'), `expected b.do.cook dropped with world_facts, got ${JSON.stringify(rebuilt.chunks)}`);
  const scNoWf = { ...sc, body: { ...sc.body, world_facts: undefined } };
  const rebuiltNoWf = await rebuildScene(t, run, 's1', scNoWf, 'new');
  assert.ok(Array.isArray(rebuiltNoWf.chunks) && rebuiltNoWf.chunks.includes('b.do.cook'), `expected b.do.cook kept when world_facts missing, got ${JSON.stringify(rebuiltNoWf.chunks)}`);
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

  const run = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-stage6c-rule-'));
  const t = await loadTree(REPO, null);
  const mkScene = (world_facts) => ({
    world: 'w', member: 'claude', name: 'Claude', report_id: 1, goal_rev: 1,
    select_in: { on: true, switches: { cut: true, facts: true, brief: true }, recall: false, links: {}, memoryIndex: false, memTime: false, hostName: '' },
    blocks: { index: '', searchNote: '', lasting: '', pf: '', front: '', failCarried: '' },
    body: {
      report: { trigger: 'periodic', me: { hp: '100/100', hunger: 68 }, farm: { plots: 14, in_view: 14, empty: 5, growing: 0, dry: 2, ripe: 3, seeds: 'HeartBerrySeed 4' }, host_order: null, host_orders_open: [], goal_now: { text: '없음' } },
      vitals_facts: { v: 1, unix: 1, hp: { now: 100, max: 100, tile: [0, 0] }, can_recover_grave: false, fights: [], last_fight_downs: 0, downs: [], losses: [], open_requests: [] },
      world_facts,
    },
  });
  const wfBase = { v: 3, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [] }, cook: { has_output: false }, food: { hunger: 68 }, farm: { has_work: false }, experience: { recent: [] } };
  const rDrop = await rebuildScene(t, run, 's1', mkScene(wfBase), 'new');
  const rKeep = await rebuildScene(t, run, 's2', mkScene({ ...wfBase, farm: { has_work: true } }), 'new');
  const rUnk = await rebuildScene(t, run, 's3', mkScene(undefined), 'new');
  assert.ok(Array.isArray(rDrop.chunks) && !rDrop.chunks.includes('b.do.farm'), `expected b.do.farm dropped when farm.has_work=false, got ${JSON.stringify(rDrop.chunks)}`);
  assert.ok(Array.isArray(rKeep.chunks) && rKeep.chunks.includes('b.do.farm'), `expected b.do.farm kept when farm.has_work=true, got ${JSON.stringify(rKeep.chunks)}`);
  assert.ok(Array.isArray(rUnk.chunks) && rUnk.chunks.includes('b.do.farm'), `expected b.do.farm kept when world_facts missing, got ${JSON.stringify(rUnk.chunks)}`);
});

test('reverse guard: every FACTS.stage is either "none" or a defined stage key in stage-rules.json', () => {
  const rules = loadStageRules();
  const stageKeys = new Set(Object.keys(rules).filter((k) => /^\d+[a-z]?$/.test(k)));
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
    const run = fs.mkdtempSync(path.join(os.tmpdir(), `pc-kind-${k.id}-`));
    fs.mkdirSync(path.join(run, 'prompts', 's1'), { recursive: true });
    fs.writeFileSync(path.join(run, 'prompts', 's1', 'old.txt'), prompt({ me: { hp: '100/100' } }));
    fs.writeFileSync(path.join(run, 'prompts', 's1', 'new.txt'), prompt(SYNTHETIC[k.id]));
    const m = metrics({ run, stage: k.stage, allowUnmeasured: true });
    assert.equal(m.rule.b, 'fail', `synthetic positive for '${k.id}' at stage ${k.stage} must fail rule.b`);

    // Single-run metricsSingle must also fail rule.b (and rule.conflicts[k.fact] when configured) with ok === false
    const singleDir = fs.mkdtempSync(path.join(os.tmpdir(), `pc-single-kind-${k.id}-`));
    fs.writeFileSync(path.join(singleDir, '01.txt'), prompt(SYNTHETIC[k.id]));
    const ms = metricsSingle({ promptsDir: singleDir, stage: k.stage, allowUnmeasured: true });
    assert.match(ms.rule.b, /^fail/, `metricsSingle for '${k.id}' at stage ${k.stage} must fail rule.b`);
    if (rules[String(k.stage)]?.conflicts?.[k.fact]) {
      assert.match(ms.rule.conflicts[k.fact], /^fail/, `metricsSingle for '${k.id}' must fail rule.conflicts['${k.fact}']`);
    }
    assert.equal(ms.ok, false, `metricsSingle for '${k.id}' must have ok === false`);
  }

  // farm.work has no conflict kind, so verify its single-run failure path via rule.conflicts['farm.work']
  const farmWorkDir = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-single-farmwork-'));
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
  for (const [stage, entry] of Object.entries(rules).filter(([k]) => /^\d+[a-z]?$/.test(k))) {
    if (stage !== '1' && (entry.a === 'down' || entry.a === 'not_up')) {
      assert.ok(FACTS.some((f) => String(f.stage) === stage), `stage ${stage} has a=${entry.a} but no FACTS extractor`);
    }
    if (entry.b === 'zero_or_down' || entry.b === 'down') {
      assert.ok(kinds.some((k) => !k.regression_only && String(k.stage) === stage), `stage ${stage} has b=${entry.b} but no active conflict kind`);
    }
  }
});
