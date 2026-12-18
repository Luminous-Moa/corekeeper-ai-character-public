// four-zone-compare.test.mjs — F1-9 static-import DB diff detection, F1-15 flat/4-zone canonical comparator,
// consecutive timeline/recent boundary check, firstreport/live-audit/misread 4-zone support, and fair cross-shape
// blind pipeline (--build-record, prompt_sha/fake/build_sig isolation, 0-pair failure, q4 tally, --fake end-to-end).
// Pure Node, zero dotnet/LLM.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { detectShape, hasMixedFourZoneKeys, toCanonicalFlat, isAbsorbedInFourZone, checkTimelineBoundary } from '../report-shape.mjs';
import { FACTS, parsePrompt, measure, findObsLowerLeaks7b } from '../facts.mjs';
import { metrics, metricsSingle, pickScenes, kindOf, loadKinds, isEndedAccountedInFourZone } from '../metrics.mjs';
import { diffReports, inPaths } from '../firstreport.mjs';
import { PHRASE_CHECKS } from '../live-audit.mjs';
import { extractMisread, MAPPED_CHUNK_RULES } from '../misread.mjs';
import { staticRelativeSpecifiers, collectDbReadModules, compareDbReadCode, build9b2, sysHashOf, promptText } from '../rebuild.mjs';
import { blindRun, fakeChat, seatsOf, parseRuns, VIA_OK } from '../blind-run.mjs';
import { packMain, packReask, neutralizeShapeHints } from '../blind-pack.mjs';
import { fakeJudge, readRun, readMd, writeRead } from '../blind-read.mjs';
import { checkRunBoundary } from '../boundary.mjs';
import { createSceneRecord } from '../../ai-bridge/scene-record.mjs';
import { makeScenes, REPO, G, KG } from '../fixture.mjs';
import { pick, makeTree, saveManifest, readJson, writeJson, bridgeDir } from '../scene.mjs';
import { makePrompt } from './test-inputs.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const CLI = path.resolve(HERE, '..', 'cli.mjs');
const EXAMPLE_PATH = path.resolve(HERE, '..', 'four-zone-spec.example.json');
const EXAMPLE_4Z = JSON.parse(fs.readFileSync(EXAMPLE_PATH, 'utf8'));
const HAS_KG = fs.existsSync(path.join(KG, 'current.txt'));

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-4zone-'));
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });

const promptOf = (report, opts = {}) => makePrompt(report, { ...opts, tail: '답은 JSON 하나만.\n' });
const sha256Text = (s) => crypto.createHash('sha256').update(s, 'utf8').digest('hex');

// Independently authored 9963fe631 flat report fixture matching EXAMPLE_4Z (never derived via toCanonicalFlat).
function makeIndependentFlat9963({ withFlatDup = false, includeDerivedEvents = false } = {}) {
  const flat = {
    trigger: 'plan_step_failed',
    report_slim: true,
    goal_now: withFlatDup
      ? { text: '구리 광석(CopperOre) 5개 모으기', by: 'llm', for_s: 30 }
      : { text: '없음', by: 'none' },
    plan: {
      stopped: {
        at: 'farm HeartBerrySeed rect:14,-6,15,-6 mode=plant',
        why: '붙잡힘 — 막힘(된 칸 0/2), 까닭은 why_ended',
        left: ['smelt CopperBar 4'],
      },
      short: '구리 광석 4개 모자람',
    },
    plan_max: 0,
    host_order: {
      id: 4,
      text: '구리 주괴도 같이 준비해 줘',
      state: '받음',
      active: true,
      ago_s: 25,
    },
    host_orders_open: [
      {
        id: 3,
        text: '밭에 하트베리 심어 줘',
        state: '막힘',
        ago_s: 45,
        answer_report: 11,
      },
    ],
    craft_needed: '구리 광석(CopperOre) 4개 부족',
    expedition_observation: {
      at: '(14,-6)',
      near: ['구리 광석 3칸'],
    },
    me: {
      hp: '88/100',
      hunger: 74,
      hand: 'CopperMiningPick — 손에 듦, 내구도 16/90',
      core_dist: 16,
      tile: '14,-6',
      bag: {
        CopperOre: 2,
        HeartBerry: 6,
        HeartBerrySeed: 8,
      },
      enemies_in_view: 0,
      gear: '곡괭이 1자루: CopperMiningPick[슬롯 0, 손] 곧 부서짐(내구도 16/최대 90)',
    },
    hp_note: '안전',
    hunger_note: '보통',
    inventory_actions: {
      bag_slots: [
        {
          slot: 0,
          item: 'CopperMiningPick',
          variation: 0,
          state: '내구도 16/90',
          count: 1,
          usable: true,
        },
      ],
      equipment: '손: CopperMiningPick[슬롯 0]',
      chest_ids: [
        {
          id: 'chest:InventoryChest@42,2',
          desc: 'InventoryChest',
        },
      ],
      operations: ['equip', 'unequip', 'hold', 'store', 'take', 'drop', 'give', 'use', 'look', 'sort_chest'],
    },
    base: { where: '본 기지 (0,0)', distance: 16 },
    chests: ['InventoryChest (42,2) 28.0칸: CopperBar 10, Wood 20'],
    team: {
      members: [{ name: 'ChatGPT', goal: '기지 정리', now: '상자 정리 중', where: '본 기지 (0,0), 16칸' }],
      base: ['Furnace 1개: @6,-7 출력 CopperBar 1, 가공 중 2, 방금 읽음'],
      shared: ['CopperBar — 지금 11, 나올 것 2 | 내가 쓸 수 있는 수 지금 10·다 나오면 12'],
    },
    smelt_stations: ['station:Furnace@6,-7 출력 CopperBar 1, 가공 중 2'],
    cook: { pots: 'CookingPot (4,-5) 비어 있음', ingredients: 'HeartBerry 6', best: '없음' },
    farm: {
      plots: 6,
      in_view: 2,
      empty: 2,
      empty_all: 2,
      growing: 0,
      dry: 0,
      ripe: 0,
      next_ripe_s: 0,
      seeds: 'HeartBerrySeed 8',
      seeds_in_chests: 0,
      hoe: 'CopperHoe',
      water_can: 'WateringCan 4/5',
      water_known: 1,
    },
    can_do: {
      gather: ['CopperOre', 'Wood'],
      explore: true,
      follow: true,
      goto: true,
      craft: { 손: ['CopperHelm: CopperBar 10/4'] },
      craft_more: 0,
      place: [],
      place_more: 0,
      stations_in_view: [],
      store: true,
      home: true,
      farm: true,
      cook: true,
      smelt: {},
      hunt: ['boss:SlimeBoss@-40,12'],
      recover_grave: false,
      sleep: false,
    },
    places: [
      'station:Furnace@6,-7 화로, 9칸',
      'water:10,-4 물, 6칸',
      'boss:SlimeBoss@-40,12 보스, 56칸',
    ],
    host: { in_world: true, distance: 12, name: 'Luminous' },
    last_decision: {
      report: 11,
      ago_s: 42,
      decision: 'set',
      what: 'farm HeartBerrySeed rect:14,-6,15,-6 mode=plant',
      why: '호스트 부탁에 따라 밭 구역에 씨앗 심기 진행',
    },
    last_ended: {
      text: 'farm HeartBerrySeed rect:14,-6,15,-6 mode=plant',
      ago_s: 6,
      source: 'llm:claude#11',
      done: { n: 0, m: 2 },
    },
    why_ended: '막힘(된 칸 0/2) · 방금 — 안 된 칸 (14,-6) (15,-6) · 근거: 범위 다 봄 — 빈 칸 2칸은 Crystal — HeartBerrySeed는 Dirt에서만 자람',
    gear_alert: '곡괭이 CopperMiningPick[슬롯 0, 손] 18% 닳음 — 곧 부서짐(내구도 16/90)',
    chat: [
      { id: 18, ago_s: 180, from: 'Luminous', who: 'Luminous', host: true, text: '밭 정리부터 해 보자' },
      { id: 21, ago_s: 25, from: 'Luminous', who: 'Luminous', host: true, to: 'Claude', to_me: true, text: '@Claude 구리 주괴도 같이 준비해 줘' },
    ],
    recent_fights: [
      '4분 전 케이블링 1마리 처치',
      '15초 전 슬라임 1마리 처치(피해 12)',
    ],
    recent_downs: [
      '15분 전 쓰러짐(동굴 20,-30)',
    ],
    recent_failures: [
      {
        ago_s: 8,
        act: 'farm.plant',
        item: 'HeartBerrySeed',
        count: 2,
        last_ago_s: 8,
        targets: ['(14,-6)', '(15,-6)'],
        why: '빈 칸 2칸은 Crystal — HeartBerrySeed는 Dirt·Nature·Clay·Turf·Meadow·Oasis에서만 자람',
      },
    ],
    recent_ended: [
      {
        do: 'gather',
        item: 'Wood',
        count: 10,
        count_is: 'total',
        end: 'completed',
        by: 'llm',
        got: 10,
        have_then: 10,
        have_now: 20,
        ago_s: 310,
        orders: [],
      },
    ],
    experience: {
      play_hours: 1.2,
      ...(withFlatDup ? { now: '최대 체력 100' } : {}),
      recent: ['5분 전 gather:Wood×10(완료, 1분)'],
      by_goal: ['gather Wood: 성공 3, 막힘 0'],
    },
    events: [
      ...(includeDerivedEvents ? [
        '호스트 지시 #3을 따름(까닭은 last_decision(보고 #11 답))',
        '계획 1/2단계 막힘: farm HeartBerrySeed rect:14,-6,15,-6 mode=plant (된 칸 0/2)',
        '계획 1/2단계 붙잡힘(같은 단계 1번째 막힘)',
        '호스트 지시 #3을 막힘(계획 1/2단계)',
        '이 답으로 원래 계획에서 빠진 단계 1개: gather Wood 5',
      ] : []),
      '계획 2단계를 모두 끝냄',
    ],
  };
  if (withFlatDup) {
    flat.goal = { now: true, text: '구리 광석(CopperOre) 5개 모으기' };
  }
  return flat;
}

test('EX-1: four-zone-spec.example.json matches real C# 9963fe631 types/values and has 0 conflicts', () => {
  assert.equal(detectShape(EXAMPLE_4Z), 'four_zone');
  const { body, world, work } = EXAMPLE_4Z.state;
  assert.equal(typeof body.me.hunger, 'number');
  assert.equal(typeof body.me.enemies_in_view, 'number');
  assert.ok(body.me.bag && typeof body.me.bag === 'object' && !Array.isArray(body.me.bag));
  assert.ok(Array.isArray(body.inventory_actions.chest_ids) && typeof body.inventory_actions.chest_ids[0].id === 'string' && typeof body.inventory_actions.chest_ids[0].desc === 'string');
  assert.equal(typeof body.inventory_actions.bag_slots[0].variation, 'number');
  assert.equal(typeof body.inventory_actions.equipment, 'string');
  assert.equal(typeof world.base.where, 'string');
  assert.equal(typeof world.base.distance, 'number');
  assert.ok(Array.isArray(world.chests) && typeof world.chests[0] === 'string');
  assert.ok(Array.isArray(world.team.base) && typeof world.team.base[0] === 'string');
  assert.ok(Array.isArray(world.team.members) && typeof world.team.members[0] === 'object');
  assert.equal(typeof world.cook.pots, 'string');
  assert.equal(typeof world.farm.water_known, 'number');
  // CraftRecipeLine.Text format: "<Item>: <Id> <Have>/<Need>[, ...]" or "<Item>: 재료 정보 없음"
  assert.ok(world.can_do.craft && !Array.isArray(world.can_do.craft) && Array.isArray(world.can_do.craft['손']));
  assert.match(world.can_do.craft['손'][0], /^[^:]+:\s*(?:재료 정보 없음|[^,]+\s+\d+\/\d+(?:,\s*[^,]+\s+\d+\/\d+)*)$/);
  assert.ok(Array.isArray(world.can_do.gather));
  assert.equal(typeof world.can_do.recover_grave, 'boolean');
  assert.ok(world.can_do.hunt[0].startsWith('boss:'));
  // Held plan matches AIPlanHold.HeldReportJson: { stopped: { at, why, left }, short? }
  assert.ok(work.plan.stopped && typeof work.plan.stopped === 'object');
  assert.equal(typeof work.plan.stopped.at, 'string');
  assert.equal(typeof work.plan.stopped.why, 'string');
  assert.ok(Array.isArray(work.plan.stopped.left) && work.plan.stopped.left.length > 0);
  assert.equal(work.plan.step, undefined, 'held plan must not mix active step/of/now/next keys');
  assert.equal(work.plan.now, undefined, 'held plan must not mix active step/of/now/next keys');
  // AIGoalCount.cs: count_is only allows "total" or "more"
  const ended0 = EXAMPLE_4Z.recent.ended[0];
  for (const k of ['do', 'item', 'count', 'count_is', 'end', 'by', 'got', 'have_then', 'have_now', 'ago_s', 'orders']) {
    assert.ok(Object.hasOwn(ended0, k), `recent.ended[0] missing ${k}`);
  }
  assert.ok(['total', 'more'].includes(ended0.count_is), `invalid count_is: ${ended0.count_is}`);

  const m = measure(parsePrompt(promptOf(EXAMPLE_4Z)));
  for (const f of FACTS) {
    const conflicts = (m[f.id] || []).filter((x) => x.conflict);
    assert.deepEqual(conflicts, [], `example should have 0 conflicts on ${f.id}`);
  }
});

test('F1-9 unit: staticRelativeSpecifiers handles spaceless ESM, ignores strings/templates/comments, and compareDbReadCode fails on missing entry or DB_SCHEMA', () => {
  // Spaceless and all valid static ESM import/export forms
  const sampleSrc = [
    `import{read,write as w}from'./a.mjs';`,
    `export{foo,bar as baz}from'./b.mjs';`,
    `export*from'./c.mjs';`,
    `export*as ns from'../d.mjs';`,
    `import'./side.mjs';`,
    `import*as m from'./e.mjs';`,
    `import def,{x}from'./f.mjs';`,
    // Fake imports inside strings, template literals, comments, regexes, property access, dynamic import
    `const s1 = "import './fake-dq.mjs'";`,
    `const s2 = 'export * from "./fake-sq.mjs"';`,
    'const s3 = `import { x } from "./fake-tpl1.mjs" ${foo("bar")} export { y } from "./fake-tpl2.mjs"`;',
    `// import './fake-line-comment.mjs'`,
    `/* export * from './fake-block-comment.mjs' */`,
    `const re = /import '\\.\\/fake-regex\\.mjs'/g;`,
    `const dyn = () => import('./fake-dynamic.mjs');`,
    `obj.import('./fake-member.mjs');`,
    `export { localOnly }; const from = './fake-after-export.mjs';`,
  ].join('\n');
  const specs = staticRelativeSpecifiers(sampleSrc);
  assert.deepEqual(specs, ['./a.mjs', './b.mjs', './c.mjs', '../d.mjs', './side.mjs', './e.mjs', './f.mjs']);

  // Repo static collection excludes memdb-catalog.mjs and includes all DB read modules
  const mods = collectDbReadModules(REPO);
  for (const req of [
    'Tools/ai-bridge/memsql-read.mjs',
    'Tools/ai-bridge/memdb.mjs',
    'Tools/ai-bridge/memstore-db.mjs',
    'Tools/ai-bridge/memstore.mjs',
    'Tools/ai-bridge/memderive.mjs',
    'Tools/ai-bridge/memory.mjs',
    'Tools/ai-bridge/memquery.mjs',
    'Tools/ai-bridge/memrender.mjs',
    'Tools/knowledge/kg.mjs',
  ]) {
    assert.ok(mods.includes(req), `expected ${req} in collectDbReadModules`);
  }
  assert.ok(!mods.some((m) => m.endsWith('memdb-catalog.mjs')), 'unused memdb-catalog.mjs must be excluded');

  const sameCmp = compareDbReadCode(REPO, REPO);
  assert.equal(sameCmp.same, true);
  assert.deepEqual(sameCmp.changed_files, []);
  assert.equal(sameCmp.schema.old, sameCmp.schema.new);
  assert.equal(typeof sameCmp.schema.old, 'number');

  // Missing entry point in both or one tree MUST return same: false
  const emptyTreeA = path.join(T, 'empty-tree-a');
  const emptyTreeB = path.join(T, 'empty-tree-b');
  fs.mkdirSync(path.join(emptyTreeA, 'Tools', 'ai-bridge'), { recursive: true });
  fs.mkdirSync(path.join(emptyTreeB, 'Tools', 'ai-bridge'), { recursive: true });
  const missingEntry = compareDbReadCode(emptyTreeA, emptyTreeB);
  assert.equal(missingEntry.same, false);
  assert.ok(missingEntry.reasons.some((r) => r.includes('missing DB read entry')));

  // Missing DB_SCHEMA constant (both null) MUST return same: false
  const noSchemaA = path.join(T, 'no-schema-a');
  const noSchemaB = path.join(T, 'no-schema-b');
  for (const d of [noSchemaA, noSchemaB]) {
    const b = path.join(d, 'Tools', 'ai-bridge');
    fs.mkdirSync(b, { recursive: true });
    fs.writeFileSync(path.join(b, 'memsql-read.mjs'), `import{x}from'./memstore-db.mjs';\nexport const y = x;\n`);
    fs.writeFileSync(path.join(b, 'memstore-db.mjs'), `// export const DB_SCHEMA = 1;\nexport const x = "export const DB_SCHEMA = 1";\n`);
  }
  const missingSchema = compareDbReadCode(noSchemaA, noSchemaB);
  assert.equal(missingSchema.same, false);
  assert.equal(missingSchema.schema.old, null);
  assert.equal(missingSchema.schema.new, null);
  assert.ok(missingSchema.reasons.some((r) => r.includes('missing DB_SCHEMA')));

  // Spaceless import chain change is detected
  const chainA = path.join(T, 'chain-a');
  const chainB = path.join(T, 'chain-b');
  for (const [d, depVal] of [[chainA, 1], [chainB, 2]]) {
    const b = path.join(d, 'Tools', 'ai-bridge');
    fs.mkdirSync(b, { recursive: true });
    fs.writeFileSync(path.join(b, 'memsql-read.mjs'), `import{x}from'./memstore-db.mjs';export*from'./dep.mjs';export const y = x;\n`);
    fs.writeFileSync(path.join(b, 'memstore-db.mjs'), `export const DB_SCHEMA = 3;\nexport const x = 1;\n`);
    fs.writeFileSync(path.join(b, 'dep.mjs'), `export const z = ${depVal};\n`);
  }
  const chainCmp = compareDbReadCode(chainA, chainB);
  assert.equal(chainCmp.same, false);
  assert.deepEqual(chainCmp.changed_files, ['Tools/ai-bridge/dep.mjs']);
});

test('F1-9 integration: build9b2 enforces 4zone forward dual 9-key strict checks, isolates memSrc=db on diff, and handles cross-shape rcDiff', async (t) => {
  if (!HAS_KG) {
    t.skip(`KG data not present at ${KG}`);
    return;
  }
  const F = await makeScenes(path.join(T, 'fx-f19'));
  const baseTree = path.join(T, 'tree-f19-old');
  const modTree = path.join(T, 'tree-f19-new');
  makeTree({ dest: baseTree, fromDir: REPO });
  fs.cpSync(baseTree, modTree, { recursive: true });
  const mqFile = path.join(bridgeDir(modTree), 'memquery.mjs');
  fs.writeFileSync(mqFile, `${fs.readFileSync(mqFile, 'utf8')}\n// diff marker\n`);

  const runDiff = path.join(T, 'run-f19-diff');
  pick({ scenes: F.scenes, aiplayers: F.aiplayers, kg: F.kg, out: runDiff });
  fs.cpSync(baseTree, path.join(runDiff, 'tree-old'), { recursive: true });
  fs.cpSync(modTree, path.join(runDiff, 'tree-new'), { recursive: true });
  saveManifest(runDiff, { g: G });

  const { loadTree, rebuildScene } = await import('../rebuild.mjs');
  const tBase = await loadTree(baseTree, F.kg);
  const makeSideSet = (oldVer, unix) => ({
    stock: { v: 2, scopes: { know: { label: '아는 상자 합(남의 몫 포함)', summed: 0, items: {}, unseen: [], noway: {} } }, outside_lines: [], stations: [], chests: [] },
    goal_facts: oldVer
      ? { v: 5, now: null, last: null, stopped: null, plan_now: null, recent_first: null, last_decision: null, plan: [], latest_order_id: 0, orders: [] }
      : { v: 6, now: null, last: null, stopped: null, shown_fail_refs: [], plan_now: null, recent_first: null, last_decision: null, plan: [], latest_order_id: 0, orders: [] },
    events_facts: oldVer ? { v: 1, events: [], chat: [] } : { v: 2, chat: [] },
    gear_facts: { v: 2, hand: { item: '', slot: -1, wear: 'none', worn: false, broken: false }, worn: [], usable_picks: 1, broken_slots: [], has_damaged_gear: false, alert: { has: false, trigger: '', items: [] }, repair_station: { known: false, x: 0, y: 0, in_bag: false, in_base: false }, maintain_options: { shown: false, count: 0 }, maintenance: { has_pending: false, pending_kind: '', has_salvage: false, has_repair: false }, shortages: null, first_repair: { shown: false, field: '' } },
    vitals_facts: { v: 1, hp: { now: 100, max: 100 }, tile: [0, 0], can_recover_grave: false, fights: [], downs: [], losses: [], open_requests: [] },
    world_facts: { v: oldVer ? 4 : 5, smelt: { has_alert: false, has_overlap: false, has_deferred: false, unknown_count: 0, stations: [] }, cook: { has_output: false }, food: { hunger: 80 }, farm: { has_work: false }, experience: { recent: [] } },
    obs_facts: { v: 1, suppressed_craft_items: [] },
    report_unix: unix,
  });

  const sceneFiles = fs.readdirSync(path.join(runDiff, 'scenes')).filter((f) => f.endsWith('.json')).sort();
  const dbSceneFile = sceneFiles.find((f) => /claude-r12\.json$/.test(f)) || sceneFiles[0];
  const fileSceneFile = sceneFiles.find((f) => /gpt-r12\.json$/.test(f)) || sceneFiles[1];
  const dbSceneId = path.basename(dbSceneFile, '.json');
  const fileSceneId = path.basename(fileSceneFile, '.json');
  const keepIds = new Set([dbSceneId, fileSceneId]);
  const DUAL_UNIX = 1794320100;
  for (const f of sceneFiles) {
    const id = path.basename(f, '.json');
    const full = path.join(runDiff, 'scenes', f);
    if (!keepIds.has(id)) { fs.rmSync(full); continue; }
    const sc = readJson(full);
    const oldSides = makeSideSet(true, DUAL_UNIX);
    const newSides = makeSideSet(false, DUAL_UNIX);
    const flatOld = { trigger: sc.body.report?.wake?.trigger || 'periodic', me: { hp: '100/100', hunger: 80, bag: {} }, host: { in_world: false }, events: [], chat: [] };
    const fzNew = {
      wake: { trigger: sc.body.report?.wake?.trigger || 'periodic' },
      timeline: [],
      state: { work: { goal_now: { text: '없음', by: 'none' } }, body: { me: { hp: '100/100', hunger: 80, bag: {} } }, world: { host: { in_world: false } } },
      recent: {},
    };
    sc.select_in = { ...sc.select_in, memSrc: id === dbSceneId ? 'db' : 'file' };
    sc.body = {
      ...sc.body,
      report: fzNew,
      report_old: flatOld,
      report_unix: DUAL_UNIX,
      report_unix_old: DUAL_UNIX,
      stock: newSides.stock,
      goal_facts: newSides.goal_facts,
      events_facts: newSides.events_facts,
      gear_facts: newSides.gear_facts,
      vitals_facts: newSides.vitals_facts,
      world_facts: newSides.world_facts,
      obs_facts: newSides.obs_facts,
      stock_old: oldSides.stock,
      goal_facts_old: oldSides.goal_facts,
      events_facts_old: oldSides.events_facts,
      gear_facts_old: oldSides.gear_facts,
      vitals_facts_old: oldSides.vitals_facts,
      world_facts_old: oldSides.world_facts,
      obs_facts_old: oldSides.obs_facts,
    };
    const rb = await rebuildScene(tBase, runDiff, id, sc, 'new', { rebuildIndex: true });
    sc.blocks = { ...sc.blocks, index: rb.index, resultChain: '' };
    sc.out = { ...sc.out, brief: rb.brief, turn: rb.turn, sys_hash: rb.sys_hash };
    writeJson(full, sc);
  }
  saveManifest(runDiff, { scenes: [...keepIds].sort() });

  const resDiff = await build9b2(runDiff, { stage: '4zone', identity: false });
  assert.equal(resDiff.stage, '4zone');
  assert.equal(resDiff.prompts_dir, 'prompts-4zone');
  assert.ok(resDiff.db_read_diff, 'db_read_diff must be recorded');
  assert.deepEqual(resDiff.db_read_diff.changed_files, ['Tools/ai-bridge/memquery.mjs']);
  assert.deepEqual(resDiff.db_read_diff.affected_scenes, [dbSceneId]);
  assert.equal(resDiff.uncomparable, 1);
  assert.equal(resDiff.uncomparable_scenes[0].id, dbSceneId);
  assert.equal(resDiff.uncomparable_scenes[0].reason, 'db_read_code_diff');
  assert.equal(resDiff.compared, 1, 'memSrc=file scene must remain comparable');
  const fileRow = resDiff.rows.find((r) => r.id === fileSceneId);
  assert.equal(fileRow.comparable, true);
  assert.deepEqual(fileRow.shape, { old: 'flat', new: 'four_zone' });
  assert.match(fileRow.prompt_sha?.old || '', /^[0-9a-f]{64}$/);
  assert.match(fileRow.prompt_sha?.new || '', /^[0-9a-f]{64}$/);
  assert.equal(
    fileRow.prompt_sha.new,
    crypto.createHash('sha256').update(fs.readFileSync(path.join(runDiff, 'prompts-4zone', fileSceneId, 'new.txt'))).digest('hex'),
  );
  assert.ok(!fs.existsSync(path.join(runDiff, 'prompts-4zone', dbSceneId)), 'db scene must not enter prompts pool');

  // Even when 0 db scenes are affected (e.g. all file), !dbDiff.same still records db_read_diff summary
  const runDiffFileOnly = path.join(T, 'run-f19-diff-fileonly');
  fs.cpSync(runDiff, runDiffFileOnly, { recursive: true });
  const dbScPath = path.join(runDiffFileOnly, 'scenes', `${dbSceneId}.json`);
  const dbSc = readJson(dbScPath);
  dbSc.select_in.memSrc = 'file';
  writeJson(dbScPath, dbSc);
  const resFileOnly = await build9b2(runDiffFileOnly, { stage: '4zone', identity: false, strict: true });
  assert.ok(resFileOnly.db_read_diff, 'db_read_diff summary must be recorded whenever !dbDiff.same');
  assert.deepEqual(resFileOnly.db_read_diff.affected_scenes, []);
  assert.equal(resFileOnly.compared, 2);
  assert.equal(resFileOnly.ok, true);

  // Same DB code: db scene is NOT separated as db_read_code_diff
  const runSame = path.join(T, 'run-f19-same');
  fs.cpSync(runDiff, runSame, { recursive: true });
  fs.rmSync(path.join(runSame, 'tree-new'), { recursive: true, force: true });
  fs.cpSync(baseTree, path.join(runSame, 'tree-new'), { recursive: true });
  const resSame = await build9b2(runSame, { stage: '4zone', identity: false, strict: true });
  assert.equal(resSame.db_read_diff, undefined);
  assert.equal(resSame.compared, 2);
  assert.equal(resSame.uncomparable, 0);
  assert.equal(resSame.ok, true);

  // Strict 4zone negative validation cases (reverse direction, same shape, 5th key, missing report_unix_old, missing side-fact, wrong schema version)
  const runNegBase = path.join(T, 'run-4z-neg-base');
  fs.cpSync(runSame, runNegBase, { recursive: true });
  fs.rmSync(path.join(runNegBase, 'scenes', `${dbSceneId}.json`));
  saveManifest(runNegBase, { scenes: [fileSceneId] });
  const testNeg = async (tag, mutate, wantReason) => {
    const d = path.join(T, `run-4z-neg-${tag}`);
    fs.cpSync(runNegBase, d, { recursive: true });
    const fp = path.join(d, 'scenes', `${fileSceneId}.json`);
    const sc = readJson(fp);
    mutate(sc);
    writeJson(fp, sc);
    const res = await build9b2(d, { stage: '4zone', identity: false, strict: true });
    assert.equal(res.ok, false, `${tag}: strict build must fail`);
    assert.equal(res.compared, 0, `${tag}: must adopt 0 scenes`);
    assert.equal(res.uncomparable_scenes[0]?.reason, wantReason, `${tag}: expected ${wantReason}, got ${JSON.stringify(res.uncomparable_scenes)}`);
  };
  await testNeg('reverse', (sc) => { const tmp = sc.body.report; sc.body.report = sc.body.report_old; sc.body.report_old = tmp; }, 'invalid_4zone_shape');
  await testNeg('same-shape', (sc) => { sc.body.report_old = structuredClone(sc.body.report); }, 'invalid_4zone_shape');
  await testNeg('fifth-key-new', (sc) => { sc.body.report = { ...sc.body.report, extra_key: 1 }; }, 'invalid_4zone_shape');
  await testNeg('mixed-key-old', (sc) => { sc.body.report_old = { ...sc.body.report_old, wake: { trigger: 'periodic' } }; }, 'invalid_4zone_shape');
  await testNeg('missing-unix-old', (sc) => { delete sc.body.report_unix_old; }, 'clock_mismatch');
  await testNeg('missing-both-obs', (sc) => { delete sc.body.obs_facts; delete sc.body.obs_facts_old; }, 'missing_pair');
  await testNeg('wrong-ver-old', (sc) => { sc.body.goal_facts_old.v = 6; }, 'side_fact_version_mismatch');
  await testNeg('wrong-ver-new', (sc) => { sc.body.world_facts.v = 4; }, 'side_fact_version_mismatch');

  // Cross-shape rcDiff in real forward direction (old=flat+v5, new=four_zone+v6):
  const runRc = path.join(T, 'run-f19-rc');
  fs.cpSync(runNegBase, runRc, { recursive: true });
  const rcFile = path.join(runRc, 'scenes', `${fileSceneId}.json`);
  const setForwardRc = async (flatRep, fzRep, oldLast, newLast) => {
    const sc = readJson(rcFile);
    sc.body.report_old = flatRep;
    sc.body.report = fzRep;
    sc.body.goal_facts_old = { ...makeSideSet(true, DUAL_UNIX).goal_facts, last: oldLast };
    sc.body.goal_facts = { ...makeSideSet(false, DUAL_UNIX).goal_facts, last: newLast };
    const rb = await rebuildScene(tBase, runRc, fileSceneId, sc, 'new', { rebuildIndex: true });
    sc.blocks = { ...sc.blocks, index: rb.index, resultChain: '' };
    sc.out = { ...sc.out, brief: rb.brief, turn: rb.turn, sys_hash: rb.sys_hash };
    writeJson(rcFile, sc);
  };

  // (a) Same-interval farm block with matching change + again + accepted_by -> MUST be comparable
  const fzFarmSame = structuredClone(EXAMPLE_4Z);
  const fzStep = fzFarmSame.timeline.find((x) => x.kind === 'step_end');
  fzStep.accepted_by = 12;
  fzStep.again = '같은 밭 다시 막힘';
  fzStep.change = '땅이 지난 막힘 때와 같음';
  const flatFarmSame = makeIndependentFlat9963();
  flatFarmSame.why_ended = '막힘(된 칸 0/2) · 받아들임(보고 #12) · 방금 — 같은 밭 다시 막힘 · 안 된 칸 (14,-6) (15,-6) · 땅이 지난 막힘 때와 같음 · 근거: 범위 다 봄 — 빈 칸 2칸은 Crystal — HeartBerrySeed는 Dirt에서만 자람';
  await setForwardRc(
    flatFarmSame,
    fzFarmSame,
    { do: 'farm', item: 'HeartBerrySeed', mode: 'plant', where: '안 된 칸 (14,-6) (15,-6)', slot: -1, outcome: 'blocked', answer_report: 11, move_blocked: false, items: [] },
    { do: 'farm', item: 'HeartBerrySeed', mode: 'plant', where: '안 된 칸 (14,-6) (15,-6)', slot: -1, outcome: 'blocked', in_timeline: true, answer_report: 11, move_blocked: false, items: [] },
  );
  const resFarmSame = await build9b2(runRc, { stage: '4zone', identity: false, strict: true });
  assert.equal(resFarmSame.ok, true, `matching farm block with change/again/accepted_by must be comparable: ${JSON.stringify(resFarmSame.uncomparable_scenes)}`);

  // (b) Same-interval farm block with mutated change -> MUST separate as resultChain_report_dependent
  const fzFarmDiff = structuredClone(fzFarmSame);
  fzFarmDiff.timeline.find((x) => x.kind === 'step_end').change = '땅이 달라짐';
  await setForwardRc(
    flatFarmSame,
    fzFarmDiff,
    { do: 'farm', item: 'HeartBerrySeed', mode: 'plant', where: '안 된 칸 (14,-6) (15,-6)', slot: -1, outcome: 'blocked', answer_report: 11, move_blocked: false, items: [] },
    { do: 'farm', item: 'HeartBerrySeed', mode: 'plant', where: '안 된 칸 (14,-6) (15,-6)', slot: -1, outcome: 'blocked', in_timeline: true, answer_report: 11, move_blocked: false, items: [] },
  );
  const resFarmDiff = await build9b2(runRc, { stage: '4zone', identity: false });
  assert.equal(resFarmDiff.compared, 0);
  assert.equal(resFarmDiff.uncomparable_scenes[0]?.reason, 'resultChain_report_dependent');

  // (c) Next report AFTER a NON-farm block (flat still has why_ended '막힘', 4-zone has in_timeline:false) -> MUST be comparable
  const flatNextGather = { trigger: 'periodic', last_ended: { text: 'gather Wood 10', ago_s: 95 }, why_ended: '막힘 · 2분 전 — 나무 없음', me: { hp: '100/100', hunger: 80, bag: {} }, host: { in_world: false }, events: [], chat: [] };
  const fzNextGather = { wake: { trigger: 'periodic' }, timeline: [], state: { work: { goal_now: { text: '없음', by: 'none' } }, body: { me: { hp: '100/100', hunger: 80, bag: {} } }, world: { host: { in_world: false } } }, recent: {} };
  await setForwardRc(
    flatNextGather,
    fzNextGather,
    { do: 'gather', item: 'Wood', mode: '', where: '', slot: -1, outcome: 'blocked', answer_report: 10, move_blocked: false, items: [] },
    { do: 'gather', item: 'Wood', mode: '', where: '', slot: -1, outcome: 'blocked', in_timeline: false, answer_report: 10, move_blocked: false, items: [] },
  );
  const resNextGather = await build9b2(runRc, { stage: '4zone', identity: false, strict: true });
  assert.equal(resNextGather.ok, true, `non-farm next report after block must be comparable: ${JSON.stringify(resNextGather.uncomparable_scenes)}`);

  // (d) Next report AFTER a FARM block (flat still has why_ended '막힘', 4-zone has in_timeline:false) -> MUST separate as resultChain_report_dependent
  const flatNextFarm = { trigger: 'periodic', last_ended: { text: 'farm HeartBerrySeed rect:14,-6,15,-6 mode=plant', ago_s: 95 }, why_ended: '막힘 · 2분 전 — 빈 칸 없음', me: { hp: '100/100', hunger: 80, bag: {} }, host: { in_world: false }, events: [], chat: [] };
  await setForwardRc(
    flatNextFarm,
    fzNextGather,
    { do: 'farm', item: 'HeartBerrySeed', mode: 'plant', where: '', slot: -1, outcome: 'blocked', answer_report: 10, move_blocked: false, items: [] },
    { do: 'farm', item: 'HeartBerrySeed', mode: 'plant', where: '', slot: -1, outcome: 'blocked', in_timeline: false, answer_report: 10, move_blocked: false, items: [] },
  );
  const resNextFarm = await build9b2(runRc, { stage: '4zone', identity: false });
  assert.equal(resNextFarm.compared, 0);
  assert.equal(resNextFarm.uncomparable_scenes[0]?.reason, 'resultChain_report_dependent');
});

test('F1-15: independent 9963fe631 flat vs 4-zone comparator, absorbed effects, non-string obs merge, host_stop.effects, at paths, and negative mutations', () => {
  assert.equal(FACTS.length, 31, 'FACTS must have all 31 finders');
  const kinds = loadKinds();

  // Verify display `at` paths on 4-zone measure
  const mEx = measure(parsePrompt(promptOf(EXAMPLE_4Z)));
  assert.equal(mEx['hp.now'][0].list[0].at, 'state.body.me.hp');
  assert.equal(mEx['host.dist'][0].list[0].at, 'state.world.host.distance');
  assert.equal(mEx['gear.durability'].some((k) => k.list.some((o) => o.at === 'timeline[kind=gear_alert]')), true);

  // Verify toCanonicalFlat merges non-string object state.work.maintenance/execution with timeline observations and projects host_stop.effects
  const obsFz = structuredClone(EXAMPLE_4Z);
  obsFz.state.work.maintenance = { pending_slots: [0], mode: 'repair' };
  obsFz.state.work.execution = { step_ticks: 12 };
  obsFz.timeline.push({ kind: 'maintenance_result', ago_s: 3, text: '수리 완료: CopperMiningPick' });
  obsFz.timeline.push({ kind: 'execution_observation', ago_s: 2, text: '실행 쪽(아래층) 누출' });
  obsFz.timeline.push({
    kind: 'host_stop',
    ago_s: 1,
    effects: [
      { kind: 'plan_dropped', target: 'step 1/2', detail: '호스트 중지' },
      { kind: 'order_changed', target: 'order#3', state: '취소' },
    ],
  });
  const projObs = toCanonicalFlat(obsFz);
  assert.deepEqual(projObs.flat.maintenance_observation.pending_slots, [0]);
  assert.equal(projObs.flat.maintenance_observation.result, '수리 완료: CopperMiningPick');
  assert.equal(projObs.flat.execution_observation.step_ticks, 12);
  assert.equal(projObs.flat.execution_observation.result, '실행 쪽(아래층) 누출');
  assert.ok(findObsLowerLeaks7b(obsFz).length > 0, 'lower-layer leak in merged object execution_observation must still be caught');
  assert.ok(projObs.flat.events.some((e) => e.includes('plan_dropped') && e.includes('호스트 중지')), 'host_stop.effects must be projected');
  assert.ok(projObs.flat.events.some((e) => e.includes('order_changed') && e.includes('order#3')), 'host_stop.effects order_changed must be projected');

  // Every conflict kind M-a ~ M-k fires on 4-zone reports, fails metricsSingle, and carries 4-zone `at` display paths
  const make4z = (patch) => ({
    wake: { trigger: 'periodic', ...(patch.wake || {}) },
    timeline: patch.timeline || [],
    state: {
      work: { goal_now: { text: '없음', by: 'none' }, ...(patch.work || {}) },
      body: { me: { hp: '100/100', hunger: 80, bag: {}, enemies_in_view: 0 }, ...(patch.body || {}) },
      world: { base: { where: '본 기지 (0,0)', distance: 0 }, chests: [], can_do: {}, places: [], host: { in_world: true, distance: 10 }, ...(patch.world || {}) },
    },
    recent: { ...(patch.recent || {}) },
  });
  const SYNTH_4Z = {
    'M-a': make4z({
      body: { me: { hp: '100/100', gear: '곡괭이 1자루: WoodMiningPick[슬롯 0, 손] 닳음(내구도 18/최대 88)' } },
      timeline: [{ kind: 'gear_alert', ago_s: 5, text: 'WoodMiningPick[슬롯 0] 곧 부서짐(내구도 26/88)' }],
    }),
    'M-b': make4z({
      timeline: [{ kind: 'step_end', ago_s: 109, step: '상자에서 꺼내기 CopperOre 22개', outcome: 'completed' }],
      recent: { experience: { recent: ['방금 take:CopperOre×22(완료, 0분)'] } },
    }),
    'M-c': make4z({
      world: { chests: ['InventoryChest (3,4) 2.0칸: CopperOre 5'] },
      body: { inventory_actions: { chest_ids: [{ id: 'chest:3,4', desc: 'InventoryChest, 안 열어 봄' }] } },
    }),
    'M-d': make4z({
      timeline: [{ kind: 'step_end', ago_s: 3, step: 'gather Wood 1', outcome: 'blocked', basis: '나무 없음' }],
      recent: { experience: { recent: ['방금 gather:Wood×1(LLM) → 완료, 3초'] } },
    }),
    'M-e': make4z({
      timeline: [{ kind: 'step_end', ago_s: 2, step: 'store base', outcome: 'completed', basis: '끝' }],
      work: { plan: { stopped: { at: 'store base', why: '붙잡힘 — 막힘(상자 가득)' } } },
    }),
    'M-k': make4z({
      body: { me: { hp: '50/100' } },
      recent: { experience: { now: '최대 체력 120' } },
    }),
    'M-f': make4z({
      world: { cook: { ingredients: 'HeartBerry 4' } },
      body: { me: { hp: '100/100', bag: { HeartBerry: 1 } } },
    }),
    'M-g': make4z({
      world: { host: { in_world: true, distance: 10 }, visible_players: [{ name: 'Luminous', role: 'host', distance: 4 }] },
    }),
    'M-h': make4z({
      world: { farm: { seeds: 'HeartBerrySeed 5' } },
      body: { me: { hp: '100/100', bag: { HeartBerrySeed: 2 } } },
    }),
    'M-i': make4z({
      wake: { trigger: 'periodic', slim: true },
      world: { farm: { water_known: 9 }, places: ['water:1,2'], places_more: { water: 1 } },
    }),
  };
  for (const k of kinds) {
    const meas = measure(parsePrompt(promptOf(SYNTH_4Z[k.id])));
    const matched = (meas[k.fact] || []).some((entry) => entry.conflict && kindOf(k.fact, entry, kinds) === k.id);
    assert.ok(matched, `4-zone synthetic ${k.id} must match kindOf`);
    const sDir = path.join(T, `single-4z-${k.id}`);
    fs.mkdirSync(sDir, { recursive: true });
    fs.writeFileSync(path.join(sDir, '01.txt'), promptOf(SYNTH_4Z[k.id]));
    const ms = metricsSingle({ promptsDir: sDir, stage: '4zone', allowUnmeasured: true });
    assert.match(ms.rule.b, /^fail/, `metricsSingle 4zone must fail rule.b on ${k.id}`);
    assert.equal(ms.ok, false);
    const cand = ms.candidates.find((c) => c.kind === k.id);
    assert.ok(cand && Array.isArray(cand.at) && cand.at.length > 0, `4-zone candidate for ${k.id} must carry display 'at' paths`);
  }

  // Independent 9963fe631 flat fixture (with classic duplication + derived event lines) vs 4-zone report:
  // dup decreases, lost === 0 (absorbed effects covered without false lost), value_preserved === pass, top_fields omitted
  const cleanFz = structuredClone(EXAMPLE_4Z);
  cleanFz.state.work.goal_now = { text: '구리 광석(CopperOre) 5개 모으기', by: 'llm', for_s: 30 };
  cleanFz.timeline[0].effects.push({ kind: 'plan_dropped', target: 'gather Wood 5' });
  cleanFz.timeline.push({ kind: 'event', seq: 50, ago_s: 4, event_kind: 'Storage', text: '계획 2단계를 모두 끝냄' });
  const independentFlatDup = makeIndependentFlat9963({ withFlatDup: true, includeDerivedEvents: true });

  const runOk = path.join(T, 'metrics-4z-ok');
  fs.mkdirSync(path.join(runOk, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runOk, 'prompts', 's1', 'old.txt'), promptOf(independentFlatDup));
  fs.writeFileSync(path.join(runOk, 'prompts', 's1', 'new.txt'), promptOf(cleanFz));
  const mOk = metrics({ run: runOk, stage: '4zone', allowUnmeasured: true });
  assert.deepEqual(mOk.shape, { old: 'flat', new: 'four_zone' });
  assert.equal('top_fields' in mOk.size.old, false, 'cross-shape must omit top_fields');
  assert.equal('top_fields' in mOk.size.new, false, 'cross-shape must omit top_fields');
  assert.deepEqual(mOk.lost, [], `expected 0 false lost against independent flat fixture, got ${JSON.stringify(mOk.lost)}`);
  assert.ok(mOk.new.dup_stage < mOk.old.dup_stage, `expected dup drop: ${mOk.old.dup_stage} -> ${mOk.new.dup_stage}`);
  assert.equal(mOk.rule.a, 'pass');
  assert.equal(mOk.rule.b, 'pass');
  assert.equal(mOk.rule.value_preserved, 'pass');
  assert.equal(mOk.ok, true, JSON.stringify(mOk.failed_rules));

  // Negative: if 4-zone actually DROPS an absorbed effect (e.g. plan_dropped), coverage MUST fail
  const droppedEffFz = structuredClone(cleanFz);
  droppedEffFz.timeline[0].effects = droppedEffFz.timeline[0].effects.filter((e) => e.kind !== 'plan_dropped');
  const runDropEff = path.join(T, 'metrics-4z-drop-eff');
  fs.mkdirSync(path.join(runDropEff, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runDropEff, 'prompts', 's1', 'old.txt'), promptOf(independentFlatDup));
  fs.writeFileSync(path.join(runDropEff, 'prompts', 's1', 'new.txt'), promptOf(droppedEffFz));
  const mDropEff = metrics({ run: runDropEff, stage: '4zone', allowUnmeasured: true });
  assert.equal(mDropEff.rule.coverage, 'fail', 'dropping an absorbed effect present in flat events must fail coverage');

  // pickScenes at 4zone collects conflict scenes across all stages
  const picked = pickScenes({
    stage: '4zone',
    by_scene: [
      { id: 's-a', old: { kinds: ['M-a'] }, new: { kinds: [] } },
      { id: 's-g', old: { kinds: ['M-g'] }, new: { kinds: [] } },
    ],
  });
  assert.deepEqual(picked.conflict.map((x) => x.id), ['s-a', 's-g']);

  // Negative 1: hp value mutation MUST fail value_preserved and carry 4-zone `at` path in value_drifts
  const badHp = structuredClone(cleanFz);
  badHp.state.body.me.hp = '50/100';
  const runBadHp = path.join(T, 'metrics-4z-bad-hp');
  fs.mkdirSync(path.join(runBadHp, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runBadHp, 'prompts', 's1', 'old.txt'), promptOf(independentFlatDup));
  fs.writeFileSync(path.join(runBadHp, 'prompts', 's1', 'new.txt'), promptOf(badHp));
  const mBadHp = metrics({ run: runBadHp, stage: '4zone', allowUnmeasured: true });
  assert.match(mBadHp.rule.value_preserved, /^fail/);
  assert.equal(mBadHp.ok, false);
  const hpDrift = mBadHp.value_drifts.find((v) => v.fact === 'hp.now');
  assert.ok(hpDrift && hpDrift.at?.includes('state.body.me.hp'), 'value_drifts must carry 4-zone display path');

  // Negative 2: event deletion MUST fail coverage (lost)
  const badDel = structuredClone(cleanFz);
  badDel.timeline = badDel.timeline.filter((x) => x.kind !== 'event');
  const runBadDel = path.join(T, 'metrics-4z-bad-del');
  fs.mkdirSync(path.join(runBadDel, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runBadDel, 'prompts', 's1', 'old.txt'), promptOf(independentFlatDup));
  fs.writeFileSync(path.join(runBadDel, 'prompts', 's1', 'new.txt'), promptOf(badDel));
  const mBadDel = metrics({ run: runBadDel, stage: '4zone', allowUnmeasured: true });
  assert.equal(mBadDel.rule.coverage, 'fail');
  assert.equal(mBadDel.ok, false);

  // Negative 3: event duplication increases dup_stage -> rule.a fails when old/new start equal
  const flatNoDup = makeIndependentFlat9963({ withFlatDup: false, includeDerivedEvents: true });
  const fzNoDup = structuredClone(cleanFz);
  fzNoDup.state.work.goal_now = { text: '없음', by: 'none' };
  const badDup = structuredClone(fzNoDup);
  badDup.timeline.push({ kind: 'event', seq: 51, ago_s: 3, event_kind: 'Storage', text: '계획 2단계를 모두 끝냄' });
  const runBadDup = path.join(T, 'metrics-4z-bad-dup');
  fs.mkdirSync(path.join(runBadDup, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runBadDup, 'prompts', 's1', 'old.txt'), promptOf(flatNoDup));
  fs.writeFileSync(path.join(runBadDup, 'prompts', 's1', 'new.txt'), promptOf(badDup));
  const mBadDup = metrics({ run: runBadDup, stage: '4zone', allowUnmeasured: true });
  assert.equal(mBadDup.rule.a, 'fail');
  assert.equal(mBadDup.ok, false);

  // Negative 4: injected M-g conflict fails rule.b
  const badConf = structuredClone(fzNoDup);
  badConf.state.world.visible_players = [{ name: 'Luminous', role: 'host', distance: 99 }];
  const runBadConf = path.join(T, 'metrics-4z-bad-conf');
  fs.mkdirSync(path.join(runBadConf, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runBadConf, 'prompts', 's1', 'old.txt'), promptOf(flatNoDup));
  fs.writeFileSync(path.join(runBadConf, 'prompts', 's1', 'new.txt'), promptOf(badConf));
  const mBadConf = metrics({ run: runBadConf, stage: '4zone', allowUnmeasured: true });
  assert.equal(mBadConf.rule.b, 'fail');
  assert.equal(mBadConf.ok, false);
});

test('checkTimelineBoundary: verifies clean rollover and catches invalid_id, intra-section inversion, cappedOld overflow, and refusedAll chat drop', () => {
  const prev = structuredClone(EXAMPLE_4Z);
  prev.timeline.push({ kind: 'event', seq: 10, ago_s: 5, event_kind: 'Storage', text: 'ev10' });
  prev.timeline.push({ kind: 'down', id: 3, ago_s: 12, text: '12초 전 쓰러짐(1,2)' });

  const next = structuredClone(EXAMPLE_4Z);
  next.timeline = [
    { kind: 'chat', id: 22, ago_s: 4, who: 'Luminous', host: true, text: '다음 지시' },
    { kind: 'fight', id: 10, ago_s: 3, text: '3초 전 처치' },
    { kind: 'event', seq: 11, ago_s: 2, event_kind: 'Storage', text: 'ev11' },
  ];
  next.recent.chat = [...prev.recent.chat, { id: 21, ago_s: 50, who: 'Luminous', host: true, text: '@Claude 구리 주괴도 같이 준비해 줘' }];
  next.recent.fights = [...prev.recent.fights, { id: 9, ago_s: 40, text: '40초 전 슬라임 1마리 처치' }];
  next.recent.downs = [...prev.recent.downs, { id: 3, ago_s: 37, text: '37초 전 쓰러짐(1,2)' }];

  const ok = checkTimelineBoundary(prev, next);
  assert.equal(ok.ok, true, JSON.stringify(ok.violations));

  // Negative: dropped fight id 9 from next.recent
  const dropped = structuredClone(next);
  dropped.recent.fights = dropped.recent.fights.filter((x) => x.id !== 9);
  const rDrop = checkTimelineBoundary(prev, dropped);
  assert.equal(rDrop.ok, false);
  assert.ok(rDrop.violations.some((v) => v.source === 'fight' && v.kind === 'missing_from_next_recent' && v.id === 9));

  // Negative: duplicated event seq 10 in next.timeline
  const dupEv = structuredClone(next);
  dupEv.timeline.push({ kind: 'event', seq: 10, ago_s: 1, event_kind: 'Storage', text: 'dup' });
  const rDupEv = checkTimelineBoundary(prev, dupEv);
  assert.equal(rDupEv.ok, false);
  assert.ok(rDupEv.violations.some((v) => v.source === 'event' && v.kind === 'reappeared_in_next_timeline' && v.id === 10));

  // Negative: overlap between next.timeline and next.recent for chat id 22
  const overlap = structuredClone(next);
  overlap.recent.chat.push({ id: 22, ago_s: 4, who: 'Luminous', text: 'overlap' });
  const rOv = checkTimelineBoundary(prev, overlap);
  assert.equal(rOv.ok, false);
  assert.ok(rOv.violations.some((v) => v.source === 'chat' && v.kind === 'overlap_timeline_recent' && v.id === 22));

  // Negative: invalid / missing / non-finite seq or id MUST fail with invalid_id
  const badId = structuredClone(next);
  badId.timeline.push({ kind: 'event', seq: '12', ago_s: 1, event_kind: 'Storage', text: 'bad-seq' });
  badId.recent.chat.push({ ago_s: 5, who: 'Luminous', text: 'missing-id' });
  const rBadId = checkTimelineBoundary(prev, badId);
  assert.equal(rBadId.ok, false);
  assert.ok(rBadId.violations.some((v) => v.source === 'event' && v.kind === 'invalid_id'));
  assert.ok(rBadId.violations.some((v) => v.source === 'chat' && v.kind === 'invalid_id'));

  // Negative: intra-section non-monotonic order ([12, 11]) MUST fail with non_monotonic_in_section
  const reversed = structuredClone(next);
  reversed.timeline = [
    { kind: 'chat', id: 22, ago_s: 4, who: 'Luminous', text: 'c22' },
    { kind: 'fight', id: 10, ago_s: 3, text: 'f10' },
    { kind: 'event', seq: 12, ago_s: 2, event_kind: 'Storage', text: 'ev12' },
    { kind: 'event', seq: 11, ago_s: 1, event_kind: 'Storage', text: 'ev11' },
  ];
  const rRev = checkTimelineBoundary(prev, reversed);
  assert.equal(rRev.ok, false);
  assert.ok(rRev.violations.some((v) => v.source === 'event' && v.kind === 'non_monotonic_in_section' && v.id === 11));

  // Negative: cappedOld exemption bounded by nextMore (fights_more=1 cannot excuse 2 missing old fights)
  const prevTwoF = structuredClone(prev);
  prevTwoF.timeline.push({ kind: 'fight', id: 8, ago_s: 20, text: 'f8' });
  // Keep prev.timeline fights sorted [8, 9]
  prevTwoF.timeline = prevTwoF.timeline.filter((x) => x.kind !== 'fight');
  prevTwoF.timeline.push({ kind: 'fight', id: 8, ago_s: 20, text: 'f8' }, { kind: 'fight', id: 9, ago_s: 15, text: 'f9' });
  const nextCap1 = structuredClone(next);
  nextCap1.recent.fights = [{ id: 10, ago_s: 10, text: 'f10' }];
  nextCap1.recent.fights_more = 1;
  nextCap1.timeline = nextCap1.timeline.map((x) => (x.kind === 'fight' ? { ...x, id: 11 } : x));
  const rCapFail = checkTimelineBoundary(prevTwoF, nextCap1);
  assert.equal(rCapFail.ok, false);
  assert.ok(rCapFail.violations.some((v) => v.source === 'fight' && v.kind === 'missing_from_next_recent'));
  // With fights_more = 2, 2 capped old fights are allowed
  nextCap1.recent.fights_more = 2;
  assert.equal(checkTimelineBoundary(prevTwoF, nextCap1).ok, true);

  // Exception: refusedAll allows chat rewind ONLY when prev.timeline chat survives in next.timeline or next.recent
  const rewound = structuredClone(next);
  rewound.timeline.unshift({ kind: 'chat', id: 21, ago_s: 25, who: 'Luminous', text: 'rewound' });
  rewound.recent.chat = prev.recent.chat;
  assert.equal(checkTimelineBoundary(prev, rewound).ok, false);
  assert.equal(checkTimelineBoundary(prev, rewound, { refusedAll: true }).ok, true);

  // Negative: refusedAll=true MUST still fail if prev.timeline chat id 21 vanished from both next.timeline and next.recent
  const refusedLost = structuredClone(next);
  refusedLost.recent.chat = prev.recent.chat;
  const rRefLost = checkTimelineBoundary(prev, refusedLost, { refusedAll: true });
  assert.equal(rRefLost.ok, false);
  assert.ok(rRefLost.violations.some((v) => v.source === 'chat' && v.kind === 'missing_from_next_recent' && v.id === 21));
});

test('firstreport, live-audit, and misread handle 4-zone timeline kinds, effects free-text, wake.trigger fallback, and multiple step_end', () => {
  assert.equal(inPaths('timeline[2].ago_s', ['timeline[].ago_s']), true);
  assert.equal(inPaths('recent.chat[0].text', ['recent.chat[].text']), true);
  assert.equal(inPaths('experience.recent[1]', ['experience.recent[0]']), false);

  // diffReports masks time-bearing timeline kinds (fight/down/smelt_alert/smelt_overlap) in both strictTime modes
  const a = structuredClone(EXAMPLE_4Z);
  a.timeline.push(
    { kind: 'down', id: 3, ago_s: 12, text: '12초 전 쓰러짐(1,2)' },
    { kind: 'smelt_alert', ago_s: 5, text: '화로 출력 2분 전 완료' },
    { kind: 'smelt_overlap', ago_s: 4, text: '겹침 1분 전 감지' },
    { kind: 'event', seq: 50, ago_s: 2, event_kind: 'Storage', text: '5초 기다려' },
  );
  const b = structuredClone(a);
  b.timeline[1].ago_s = 99;
  b.timeline[3].text = '16초 전 슬라임 1마리 처치(피해 12)'; // kind=fight
  b.timeline[6].text = '13초 전 쓰러짐(1,2)'; // kind=down
  b.timeline[7].text = '화로 출력 3분 전 완료'; // kind=smelt_alert
  b.timeline[8].text = '겹침 2분 전 감지'; // kind=smelt_overlap
  b.recent.chat[0].ago_s = 250;
  b.recent.fights[0].text = '5분 전 케이블링 1마리 처치';
  b.state.world.team.base = ['Furnace 1개: @6,-7 출력 CopperBar 1, 가공 중 2, 2분 전 읽음'];
  assert.equal(diffReports(a, b, { mask: true, strictTime: true }).same, true);
  assert.equal(diffReports(a, b, { mask: true, strictTime: false }).same, true);

  // Free-form text in recent.chat, timeline[kind=chat], timeline[kind=event], and timeline[].effects[].detail MUST NEVER be masked
  for (const strictTime of [false, true]) {
    const aChat = structuredClone(a), bChat = structuredClone(a);
    aChat.recent.chat[0].text = '5초 뒤에 와';
    bChat.recent.chat[0].text = '6초 뒤에 와';
    assert.equal(diffReports(aChat, bChat, { mask: true, strictTime }).same, false);

    const aTlChat = structuredClone(a), bTlChat = structuredClone(a);
    aTlChat.timeline[1].text = '@Claude 5초 뒤에 구리 주괴 준비';
    bTlChat.timeline[1].text = '@Claude 6초 뒤에 구리 주괴 준비';
    assert.equal(diffReports(aTlChat, bTlChat, { mask: true, strictTime }).same, false);

    const aEv = structuredClone(a), bEv = structuredClone(a);
    aEv.timeline[9].text = '5초 기다려';
    bEv.timeline[9].text = '6초 기다려';
    assert.equal(diffReports(aEv, bEv, { mask: true, strictTime }).same, false);

    const aEff = structuredClone(a), bEff = structuredClone(a);
    aEff.timeline[5].effects[0].detail = '5초 뒤 재시도';
    bEff.timeline[5].effects[0].detail = '6초 뒤 재시도';
    assert.equal(diffReports(aEff, bEff, { mask: true, strictTime }).same, false);
  }

  // live-audit PHRASE_CHECKS on 4-zone report
  const fzHost = structuredClone(EXAMPLE_4Z);
  fzHost.wake.trigger = 'host_said';
  fzHost.timeline.push({ kind: 'execution_observation', ago_s: 2, text: '실행 쪽(아래층) 누출' });
  const hostCheck = PHRASE_CHECKS.find((p) => p.id === 'host_no_recipe');
  const e2Check = PHRASE_CHECKS.find((p) => p.id === 'e2_lower_leak');
  assert.equal(hostCheck.eligible({ report: fzHost, sel: { facts: 1 } }), true);
  assert.equal(e2Check.eligible({ report: fzHost, lowerEvidence: {} }), true);
  assert.equal(e2Check.match({ report: fzHost }), true);

  // misread MAPPED_CHUNK_RULES: wake.trigger fallback when row.trigger is omitted, plus earlier blocked step_end in multi-step_end timeline
  const fzPeriodic = structuredClone(EXAMPLE_4Z);
  fzPeriodic.wake.trigger = 'periodic';
  assert.equal(MAPPED_CHUNK_RULES['b.r.periodic']({ ans: { decision: 'set' }, row: {}, report: fzPeriodic }), true);

  const fzFightEnd = structuredClone(EXAMPLE_4Z);
  fzFightEnd.wake.trigger = 'fight_end';
  assert.equal(MAPPED_CHUNK_RULES['b.r.problem']({ ans: { decision: 'keep' }, row: {}, report: fzFightEnd }), true);

  const fzMultiStepEnd = structuredClone(EXAMPLE_4Z);
  fzMultiStepEnd.timeline = [
    { kind: 'step_end', ago_s: 10, step: 'gather CopperOre 5', outcome: 'blocked', basis: '광맥 없음' },
    { kind: 'step_end', ago_s: 2, step: 'home', outcome: 'completed' },
  ];
  // Direct call: row.trigger omitted (uses wake.trigger='plan_step_failed'), ans is 'set' (not 'keep'), last step_end is 'completed',
  // yet the earlier step_end is 'blocked' -> b.r.stalled MUST match!
  assert.equal(
    MAPPED_CHUNK_RULES['b.r.stalled']({ ans: { decision: 'set' }, row: {}, report: EXAMPLE_4Z, nextReport: fzMultiStepEnd }),
    true,
  );

  // extractMisread end-to-end with missing row.trigger and multi-step_end nextReport
  const mDir = path.join(T, 'misread-4z');
  const pDir = path.join(mDir, 'prompts');
  fs.mkdirSync(pDir, { recursive: true });
  const fzRej = structuredClone(fzMultiStepEnd);
  fzRej.timeline.push({ kind: 'answer_rejected', report: 1, ago_s: 1, reason: 'invalid goal' });
  fs.writeFileSync(path.join(pDir, '01-claude-r1-0.txt'), `# member claude report 1\n${promptOf(EXAMPLE_4Z)}`);
  fs.writeFileSync(path.join(pDir, '02-claude-r2-0.txt'), `# member claude report 2\n${promptOf(fzRej)}`);
  const planFile = path.join(mDir, 'plan.jsonl');
  fs.writeFileSync(planFile, [
    JSON.stringify({ member: 'claude', report_id: 1, cli: 'claude', model: 'claude-sonnet-5-5', answer: { decision: 'set', goal: { do: 'gather', item: 'Wood', count: 5 } }, select: { dropped: ['b.r.stalled'] } }),
    JSON.stringify({ member: 'claude', report_id: 2, cli: 'claude', model: 'claude-sonnet-5-5', answer: { decision: 'set', goal: { do: 'home' } }, select: { dropped: [] } }),
  ].join('\n') + '\n');
  const { result: mr } = extractMisread({ plan: planFile, promptsDir: pDir, runId: '4z-test' });
  assert.equal(mr.ok, true);
  const c1 = mr.candidates.find((c) => c.id === 'claude-r1');
  assert.ok(c1, 'claude-r1 should be flagged via wake.trigger fallback, earlier blocked step_end, and answer_rejected');
  assert.equal(c1.trigger, 'plan_step_failed');
  assert.ok(c1.branches.includes('format_reject'));
  assert.ok(c1.branches.includes('dropped_chunk_f1_3'));
});

test('fair cross-shape blind-run/pack/read: cliZero, prompt_sha TURN tamper, fake mismatch, external build-record path, build_sig check, mixed-shape rejection, q4 tally, and --fake end-to-end', async () => {
  const run = path.join(T, 'blind-4z');
  const pDir = path.join(run, 'prompts-4zone');
  const fz1 = structuredClone(EXAMPLE_4Z);
  const flat1 = makeIndependentFlat9963({ withFlatDup: true });
  const fz2 = { wake: { trigger: 'periodic' }, timeline: [], state: { work: { goal_now: { text: '없음', by: 'none' } }, body: { me: { hp: '100/100', hunger: 80, bag: {}, enemies_in_view: 0 } }, world: { base: { where: '본 기지 (0,0)', distance: 0 }, chests: [], can_do: {}, places: [], host: { in_world: true, distance: 5 } } }, recent: {} };
  const flat2 = { trigger: 'periodic', me: { hp: '100/100' } };

  const scenes = [
    ['s01', flat1, fz1, 'OLD BRIEF ONLY LINE', 'NEW 4ZONE BRIEF ONLY LINE'],
    ['s02', flat2, fz2, 'OLD BRIEF 2', 'NEW 4ZONE BRIEF 2'],
    ['s03', flat1, fz1, 'OLD BRIEF 3', 'NEW 4ZONE BRIEF 3'],
    ['s04', flat2, fz2, 'OLD BRIEF 4', 'NEW 4ZONE BRIEF 4'],
    ['s05', flat1, fz1, 'OLD BRIEF 5', 'NEW 4ZONE BRIEF 5'],
    ['s06', flat2, fz2, 'OLD BRIEF 6', 'NEW 4ZONE BRIEF 6'],
  ];
  const rows = [];
  for (const [id, oldRep, newRep, oldBrief, newBrief] of scenes) {
    const dir = path.join(pDir, id);
    fs.mkdirSync(dir, { recursive: true });
    const oldTurn = `이번 구간 보고(JSON):\n${JSON.stringify(oldRep)}\n\n답은 JSON 하나만.`;
    const newTurn = `이번 구간 보고(JSON):\n${JSON.stringify(newRep)}\n\n답은 JSON 하나만.`;
    const oldTxt = promptText(oldBrief, oldTurn);
    const newTxt = promptText(newBrief, newTurn);
    fs.writeFileSync(path.join(dir, 'old.txt'), oldTxt);
    fs.writeFileSync(path.join(dir, 'new.txt'), newTxt);
    rows.push({
      id,
      comparable: true,
      origin_verified: true,
      sys_hash: { old: sysHashOf(oldBrief), new: sysHashOf(newBrief) },
      prompt_sha: { old: sha256Text(oldTxt), new: sha256Text(newTxt) },
    });
  }
  rows.push({ id: 's99-uncomp', comparable: false, origin_verified: true, reason: 'db_read_code_diff' });
  const buildRecordPath = path.join(run, 'build-4zone.json');
  writeJson(buildRecordPath, {
    ok: true,
    stage: '4zone',
    prompts_dir: 'prompts-4zone',
    build_sig: 'sig-v1-aaaaaaaa01',
    rows,
  });

  // 0-pair blind-pack MUST fail with exact "0 main comparison pairs" when promptsDir actually exists
  assert.throws(() => packMain({ run, promptsDir: pDir }), /0 main comparison pairs/);
  const cliZero = spawnSync(process.execPath, [CLI, 'blind-pack', '--run', run, '--prompts-dir', pDir], { encoding: 'utf8' });
  assert.equal(cliZero.status, 1);
  assert.match(`${cliZero.stdout}\n${cliZero.stderr}`, /0 main comparison pairs/);

  // Negative: tampering ONLY the TURN body of new.txt (keeping BRIEF/sys_hash unchanged) MUST fail prompt_sha check
  const seats = seatsOf({}, VIA_OK);
  const quiet = () => {};
  const s01NewPath = path.join(pDir, 's01', 'new.txt');
  const s01Orig = fs.readFileSync(s01NewPath, 'utf8');
  fs.writeFileSync(s01NewPath, `${s01Orig}\nTAMPERED TURN LINE`);
  await assert.rejects(
    blindRun({ run, runs: { claude: 1, gpt: 1 }, chat: fakeChat(seats), seats, fake: true, log: quiet, buildRecord: buildRecordPath }),
    /prompt_sha mismatch/,
  );
  fs.writeFileSync(s01NewPath, s01Orig);

  // blind-run refuses requesting an uncomparable scene
  await assert.rejects(
    blindRun({ run, scenes: ['s99-uncomp'], runs: { claude: 1, gpt: 1 }, chat: fakeChat(seats), seats, fake: true, log: quiet, buildRecord: buildRecordPath }),
    /not comparable/,
  );

  // Full --fake end-to-end: blind-run --build-record -> blind-pack -> blind-fake-judge -> blind-read
  const rRun = await blindRun({ run, runs: parseRuns('claude=2,gpt=4'), chat: fakeChat(seats), seats, fake: true, log: quiet, buildRecord: buildRecordPath });
  assert.equal(rRun.missing.length, 0);
  assert.equal(rRun.prompts_dir, 'prompts-4zone');
  assert.ok(rRun.build_sig);

  // Negative: mixing fake=false into a fake=true answers folder MUST be refused
  const dummyRealChat = async () => ({ ok: true, text: '{"decision":"keep"}', ms: 1, detail: '' });
  dummyRealChat.versions = async () => ({ 'claude-cli': '2.1.335', 'codex-cli': '0.167.0-alpha.4.1' });
  await assert.rejects(
    blindRun({ run, runs: { claude: 2, gpt: 4 }, chat: dummyRealChat, seats, fake: false, log: quiet, buildRecord: buildRecordPath }),
    /fake mode mismatch/,
  );

  // Negative: tampering an individual answer's build_sig MUST cause blind-pack to fail
  const ansFile = path.join(run, 'answers', 'claude', 's01-new-r1.json');
  const ansOrig = readJson(ansFile);
  writeJson(ansFile, { ...ansOrig, build_sig: 'stale-other-sig00' });
  assert.throws(() => packMain({ run, judges: 4 }), /build_sig mismatch/);
  writeJson(ansFile, ansOrig);

  // External --build-record in another directory: plan.json prompts_dir resolves relative to build_record, never silently falls back to run/prompts
  const extRun = path.join(T, 'blind-ext-run');
  fs.mkdirSync(path.join(extRun, 'prompts'), { recursive: true }); // decoy prompts/ folder
  const rExt = await blindRun({ run: extRun, runs: parseRuns('claude=2,gpt=2'), chat: fakeChat(seats), seats, fake: true, log: quiet, buildRecord: buildRecordPath });
  assert.equal(rExt.missing.length, 0);
  const pExt = packMain({ run: extRun, judges: 4 });
  assert.equal(pExt.kinds.main, 6 * 4);
  // If plan.json prompts_dir points to a missing folder, packMain MUST throw (no fallback to decoy extRun/prompts)
  const extPlanPath = path.join(extRun, 'answers', 'plan.json');
  const extPlan = readJson(extPlanPath);
  writeJson(extPlanPath, { ...extPlan, prompts_dir: 'prompts-missing-dir' });
  assert.throws(() => packMain({ run: extRun, judges: 4 }), /prompts directory from plan\.json not found/);

  // Negative: mixed same-shape + cross-shape scenes in one packet MUST fail explicitly
  const mixRun = path.join(T, 'blind-mixed');
  fs.cpSync(run, mixRun, { recursive: true });
  fs.rmSync(path.join(mixRun, 'pack'), { recursive: true, force: true });
  const mixPlanPath = path.join(mixRun, 'answers', 'plan.json');
  writeJson(mixPlanPath, { ...readJson(mixPlanPath), build_record: path.join(mixRun, 'build-4zone.json') });
  const mixS02New = path.join(mixRun, 'prompts-4zone', 's02', 'new.txt');
  fs.writeFileSync(mixS02New, promptText('NEW SAME SHAPE BRIEF', `이번 구간 보고(JSON):\n${JSON.stringify(flat2)}\n\n답은 JSON 하나만.`));
  assert.throws(() => packMain({ run: mixRun, judges: 4 }), /mixed same-shape and cross-shape/);

  // Main pack + fairness checks
  const pMain = packMain({ run, judges: 4 });
  assert.equal(pMain.kinds.main, 6 * (2 + 4));
  for (let i = 1; i <= 4; i++) {
    const md = fs.readFileSync(path.join(run, 'pack', `judge-J${i}.md`), 'utf8');
    assert.doesNotMatch(md, /### 안내문 차이/, 'cross-shape packet must not leak brief diffs');
    assert.doesNotMatch(md, /### 두 꼴이 다른 보고 칸/, 'cross-shape packet must not leak raw report diffs');
    assert.doesNotMatch(md, /X = 갑의 답/, 'cross-shape pair header must not leak 갑/을 attribution');
    assert.doesNotMatch(md, /NEW 4ZONE BRIEF ONLY LINE/, 'new brief text must not appear in packet');
    assert.doesNotMatch(md, /"wake":/, 'raw 4-zone wrapper must not appear in packet');
    const forms = fs.readFileSync(path.join(run, 'pack', `judge-J${i}.form.jsonl`), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
    assert.ok(forms.some((f) => Object.hasOwn(f, 'q4')), 'main pairs must keep q4 leakage field');
  }

  // Test blind-read q4 leakage rate aggregation with controlled X/Y/모름 judgements
  fakeJudge({ run, phase: 'main', bad: [{ scene: 's01', member: 'gpt' }] });
  const keyMain = readJson(path.join(run, 'pack', 'key.json'));
  assert.equal(keyMain.cross_shape, true);
  // Overwrite judged files to inject known q4 answers: 1/3 correct, 1/3 wrong, 1/3 모름 on main pairs
  const mainIds = Object.entries(keyMain.pairs).filter(([, p]) => p.kind === 'main').map(([id]) => id).sort();
  const q4Assign = new Map();
  mainIds.forEach((id, idx) => {
    const p = keyMain.pairs[id];
    const right = p.X.form === 'new' ? 'X' : 'Y';
    const wrong = right === 'X' ? 'Y' : 'X';
    q4Assign.set(id, idx % 3 === 0 ? right : (idx % 3 === 1 ? wrong : '모름'));
  });
  for (let i = 1; i <= 4; i++) {
    const jf = path.join(run, 'pack', `judged-J${i}.jsonl`);
    if (!fs.existsSync(jf)) continue;
    const lines = fs.readFileSync(jf, 'utf8').trim().split('\n').map((l) => JSON.parse(l));
    for (const row of lines) {
      if (q4Assign.has(row.pair)) row.q4 = q4Assign.get(row.pair);
    }
    fs.writeFileSync(jf, lines.map((l) => JSON.stringify(l)).join('\n') + '\n');
  }
  const rd1 = readRun({ run });
  writeRead(run, rd1);
  assert.equal(rd1.q4.q4_total, mainIds.length);
  assert.equal(rd1.q4.q4_correct, mainIds.length / 3);
  assert.equal(rd1.q4.q4_unknown, mainIds.length / 3);
  assert.equal(rd1.q4.q4_rate, +(1 / 3).toFixed(4));
  const mdOut = readMd(rd1);
  assert.match(mdOut, /눈가림 누출 점검\(q4\): 적중 12\/36 \(적중률 33\.3%, 모름 12\)/);
  assert.deepEqual(rd1.asked, [{ member: 'gpt', scene: 's01' }]);

  // Reask phase works on the same build_sig
  const rReask = await blindRun({ run, phase: 'reask', scenes: ['s01'], members: ['gpt'], runs: { gpt: 5 }, chat: fakeChat(seats), seats, fake: true, log: quiet, buildRecord: buildRecordPath });
  assert.equal(rReask.missing.length, 0);
  const pReask = packReask({ run, read: rd1, judges: 4 });
  assert.equal(pReask.pairs, 10);
  fakeJudge({ run, phase: 'reask', bad: [{ scene: 's01', member: 'gpt' }] });
  const rd2 = readRun({ run, reasons: { gpt: { s01: true } } });
  assert.equal(rd2.result, 'fail');

  // Changing build_sig in build-4zone.json MUST cause blind-run to refuse reusing existing answers
  const recChanged = readJson(buildRecordPath);
  recChanged.build_sig = 'sig-v2-bbbbbbbb02';
  writeJson(buildRecordPath, recChanged);
  await assert.rejects(
    blindRun({ run, runs: parseRuns('claude=2,gpt=4'), chat: fakeChat(seats), seats, fake: true, log: quiet, buildRecord: buildRecordPath }),
    /build_sig mismatch/,
  );
});

test('report-shape: exact 4-key detectShape, producer isAbsorbedInFourZone positive/negative cases, multi step_end, partial reject, and v4 schema', () => {
  // 1) detectShape requires exact 4 top-level keys (wake, timeline, state, recent)
  assert.equal(detectShape(EXAMPLE_4Z), 'four_zone');
  assert.equal(detectShape({ ...EXAMPLE_4Z, me: { hp: '10/10' } }), 'flat', 'extra flat key must be rejected');
  assert.equal(detectShape({ ...EXAMPLE_4Z, trigger: 'periodic' }), 'flat', 'extra trigger key must be rejected');
  assert.equal(detectShape({ ...EXAMPLE_4Z, extra_field: 1 }), 'flat', 'any 5th key must be rejected');
  assert.equal(detectShape({ wake: {}, timeline: [], state: {} }), 'flat', 'missing recent must be rejected');

  // 2) isAbsorbedInFourZone: positive real C# producer wordings + negative same-outcome different-step cases
  const fzAbs = {
    wake: { trigger: 'goal_stalled' },
    timeline: [
      {
        kind: 'my_decision',
        report: 20,
        ago_s: 15,
        decision: 'set',
        what: 'gather CopperOre 10',
        why: '채집 시작',
        effects: [
          { kind: 'answer_partial_rejected', detail: '명시 max_count의 원부탁이 모호함' },
        ],
      },
      {
        kind: 'down',
        id: 5,
        text: '방금 (12,-4) — 적 Slime의 공격으로 쓰러짐',
        goal: 'gather CopperOre 10',
      },
      {
        kind: 'execution_observation',
        ago_s: 10,
        text: '채굴 경로가 벽으로 막힘',
      },
      {
        kind: 'step_end',
        ago_s: 9,
        step: 'gather Wood 5',
        goal: 'gather Wood',
        outcome: 'cancelled',
        what: '내려놓음',
      },
      {
        kind: 'step_end',
        ago_s: 8,
        step: 'craft CopperPick 1',
        goal: 'craft CopperPick',
        outcome: 'system',
        what: '예외 발생',
      },
      {
        kind: 'step_end',
        ago_s: 7,
        step: 'use Mushroom',
        goal: 'use Mushroom',
        outcome: 'unknown',
        basis: '요청 수량 확보 (5/5)',
      },
      {
        kind: 'host_stop',
        ago_s: 5,
        effects: [
          { kind: 'goal_cancelled', target: 'explore', detail: '호스트 멈춤' },
          { kind: 'plan_dropped', target: 'plan', detail: '호스트 멈춤' },
        ],
      },
    ],
    state: {
      work: {
        goal_now: { text: '없음', by: 'none' },
        plan: {
          step: 1,
          of: 2,
          now: 'gather CopperOre 10',
          next: ['smelt CopperBar 5'],
          dropped: { from: 'plan', by_report: 20, steps: ['gather Wood 5'] },
        },
        goal_status: '놓을 자리 후보 없음(시야 안)',
      },
      body: { me: { hp: '90/100', hunger: 70, bag: {}, enemies_in_view: 0 } },
      world: {
        base: { where: '본 기지 (0,0)', distance: 4 },
        chests: [],
        can_do: {},
        places: [],
        host: { in_world: false },
      },
    },
    recent: {},
  };

  // Positive producer cases
  assert.equal(isAbsorbedInFourZone('쓰러짐(적 Slime의 공격)', fzAbs), true);
  assert.equal(isAbsorbedInFourZone('명시 상한의 원래 부탁을 확정하지 못해 계획을 받지 않음: 명시 max_count의 원부탁이 모호함', fzAbs), true);
  // Negative: PlanLimitRejected alone MUST NOT mask an unrelated PolicyExtraDropped rejection
  assert.equal(isAbsorbedInFourZone('보조 목표에서 뺀 항목: BadItem', fzAbs), false, 'unrelated partial rejection must not be absorbed by a different rejection kind');
  assert.equal(isAbsorbedInFourZone('실행 관측(채굴 경로가 벽으로 막힘)', fzAbs), true);
  assert.equal(isAbsorbedInFourZone('실행 관측(목표 조건 관측: 요청 수량 확보 (5/5))', fzAbs), true);
  assert.equal(isAbsorbedInFourZone('목표 호스트가 취소: explore', fzAbs), true);
  assert.equal(isAbsorbedInFourZone('목표 내려놓음(hold): gather Wood 5', fzAbs), true);
  assert.equal(isAbsorbedInFourZone('계획 1/2단계 실행 장애: craft CopperPick 1', fzAbs), true);
  assert.equal(isAbsorbedInFourZone('목표 결과 모름: use Mushroom', fzAbs), true);

  // Precision checks for partial rejections (all 6 kinds), plan_done count, plan_held step, plan_dropped target
  const fzMultiRej = structuredClone(fzAbs);
  fzMultiRej.timeline[0].effects.push(
    { kind: 'answer_partial_rejected', detail: 'extra에서 뺀 항목(모르는 품목·양의 정수가 아닌 count·중복): BadItem' },
    { kind: 'answer_partial_rejected', detail: 'avoid에서 뺀 항목: bad_tile' },
    { kind: 'answer_partial_rejected', detail: '계획을 2단계까지만 받음(3단계 이후 제외)' },
    { kind: 'answer_partial_rejected', detail: '호스트가 기지 변경을 요청하지 않음' },
    { kind: 'answer_partial_rejected', detail: 'craft Furnace 1(ChatGPT 먼저 맡음). 나머지 단계는 받음.' },
    { kind: 'plan_done', target: '계획 2단계 모두 끝냄' },
    { kind: 'plan_held', target: 'step 1/2', detail: '같은 단계 1번째 막힘' },
    { kind: 'plan_dropped', target: 'gather Wood 5' },
  );
  assert.equal(isAbsorbedInFourZone('보조 목표에서 뺀 항목: BadItem', fzMultiRej), true);
  assert.equal(isAbsorbedInFourZone('보조 목표에서 뺀 항목: OtherItem', fzMultiRej), false);
  assert.equal(isAbsorbedInFourZone('피할 곳에서 뺀 항목: bad_tile', fzMultiRej), true);
  assert.equal(isAbsorbedInFourZone('계획을 2단계까지만 받음(그 뒤 단계는 last_answer_rejected)', fzMultiRej), true);
  assert.equal(isAbsorbedInFourZone('계획을 3단계까지만 받음(그 뒤 단계는 last_answer_rejected)', fzMultiRej), false);
  assert.equal(isAbsorbedInFourZone('기지 안 바꿈: 호스트가 기지 변경을 요청하지 않음', fzMultiRej), true);
  assert.equal(isAbsorbedInFourZone('기지 안 바꿈: 다른 기지 거절 사유', fzMultiRej), false);
  assert.equal(isAbsorbedInFourZone('시설 단계 뺌: craft Furnace 1(ChatGPT 먼저 맡음)', fzMultiRej), true);
  assert.equal(isAbsorbedInFourZone('시설 단계 뺌: craft CookingPot 1(ChatGPT 먼저 맡음)', fzMultiRej), false);
  assert.equal(isAbsorbedInFourZone('계획 2단계를 모두 끝냄', fzMultiRej), true);
  assert.equal(isAbsorbedInFourZone('계획 3단계를 모두 끝냄', fzMultiRej), false, 'plan_done step count mismatch must fail');
  assert.equal(isAbsorbedInFourZone('계획 1/2단계 붙잡힘(같은 단계 1번째 막힘)', fzMultiRej), true);
  assert.equal(isAbsorbedInFourZone('계획 2/2단계 붙잡힘(같은 단계 1번째 막힘)', fzMultiRej), false, 'plan_held step index mismatch must fail');
  assert.equal(isAbsorbedInFourZone('이 답으로 원래 계획에서 빠진 단계 1개: gather Wood 5', fzMultiRej), true);
  assert.equal(isAbsorbedInFourZone('이 답으로 원래 계획에서 빠진 단계 1개: craft CopperPick 1', fzMultiRej), false, 'plan_dropped step replacement must fail');
  // Deleting 1 of 2 distinct partial rejections causes the deleted one to return false while the kept one stays true
  const fzOneDeleted = structuredClone(fzMultiRej);
  fzOneDeleted.timeline[0].effects = fzOneDeleted.timeline[0].effects.filter((e) => !String(e.detail || '').includes('BadItem'));
  assert.equal(isAbsorbedInFourZone('명시 상한의 원래 부탁을 확정하지 못해 계획을 받지 않음: 명시 max_count의 원부탁이 모호함', fzOneDeleted), true);
  assert.equal(isAbsorbedInFourZone('보조 목표에서 뺀 항목: BadItem', fzOneDeleted), false);

  // Negative cases: same outcome word for a DIFFERENT step, or unmatched down cause, MUST return false
  assert.equal(isAbsorbedInFourZone('목표 내려놓음(hold): gather CopperOre 20', fzAbs), false, 'different step with same cancelled outcome must not be absorbed');
  assert.equal(isAbsorbedInFourZone('계획 1/2단계 실행 장애: craft IronSword 1', fzAbs), false, 'different step with same system outcome must not be absorbed');
  assert.equal(isAbsorbedInFourZone('목표 결과 모름: use HeartBerry', fzAbs), false, 'different step with same unknown outcome must not be absorbed');
  assert.equal(isAbsorbedInFourZone('목표 호스트가 취소: gather TinOre 5', fzAbs), false, 'different step not in host_stop goal_cancelled must not be absorbed');
  assert.equal(isAbsorbedInFourZone('쓰러짐(적 HiveMother의 공격)', fzAbs), false, 'unmatched down cause must not be absorbed');
  assert.equal(isAbsorbedInFourZone('실행 관측(전혀 다른 관측)', fzAbs), false, 'unmatched execution observation must not be absorbed');

  // 3) toCanonicalFlat: multiple step_end preservation, answer_partial_rejected restoration, v4 schema
  const fzV4 = structuredClone(fzAbs);
  fzV4.timeline.push(
    { kind: 'fight', id: 12, text: '방금 Slime 1마리 처치' },
    { kind: 'event', seq: 33, ago_s: 2, text: '일반 사건 한 줄' },
  );
  const { flat, at, shape } = toCanonicalFlat(fzV4);
  assert.equal(shape, 'four_zone');
  // Multiple step_ends preserved (3 step_ends: last in last_ended/why_ended, earlier 2 in events + all 3 in step_ends)
  assert.equal(flat.step_ends.length, 3);
  assert.equal(flat.last_ended.text, 'use Mushroom');
  assert.match(flat.why_ended, /^결과 모름 · 방금/);
  assert.ok(flat.events.some((e) => e.includes('gather Wood 5')), 'earlier step_end 1 preserved in events');
  assert.ok(flat.events.some((e) => e.includes('craft CopperPick 1')), 'earlier step_end 2 preserved in events');
  // Partial reject restored to last_answer_rejected
  assert.equal(flat.last_answer_rejected, '명시 max_count의 원부탁이 모호함');
  assert.equal(at.last_answer_rejected, 'timeline[kind=my_decision].effects');
  // v4 schema: plan.dropped, goal_status, host without distance, fight/down without ago_s, event without event_kind
  assert.deepEqual(flat.plan_dropped, { from: 'plan', by_report: 20, steps: ['gather Wood 5'] });
  assert.equal(at.plan_dropped, 'state.work.plan.dropped');
  assert.equal(flat.goal_observation, '놓을 자리 후보 없음(시야 안)');
  assert.equal(at.goal_observation, 'state.work.goal_status');
  assert.deepEqual(flat.host, { in_world: false });
  assert.equal(at['host.distance'], undefined);
  assert.deepEqual(flat.recent_fights, ['방금 Slime 1마리 처치']);
  assert.deepEqual(flat.recent_downs, ['방금 (12,-4) — 적 Slime의 공격으로 쓰러짐']);
  assert.ok(flat.events.includes('일반 사건 한 줄'));

  // host.in_world: false (no distance) causes 0 conflicts in measure()
  const mV4 = measure(parsePrompt(promptOf(fzV4)));
  assert.deepEqual(mV4['host.dist'] || [], []);
});

test('ended.when / ended.which coverage rejects orphan EndedRow while passing step_end move and same-goal replacement suppression', () => {
  const flatWithEnded = {
    trigger: 'periodic',
    goal_now: { text: '없음', by: 'none' },
    last_ended: { text: 'gather CopperOre 5', ago_s: 12 },
    why_ended: '완료 · 방금 — 5/5 확보',
    me: { hp: '100/100', hunger: 80, bag: {} },
    host: { in_world: false },
    recent_ended: [{ do: 'gather', item: 'CopperOre', count: 5, count_is: 'total', end: 'completed', by: 'llm', got: 5, have_then: 5, have_now: 5, ago_s: 12, orders: [] }],
    experience: { play_hours: 1.0, recent: ['방금 gather:CopperOre×5(완료, 0분)'], by_goal: [] },
    events: [],
  };

  // 1) Orphan EndedRow: absent from timeline[step_end], recent.ended, recent.experience.recent, and state.work.goal_now -> coverage MUST fail
  const fzOrphan = {
    wake: { trigger: 'periodic' },
    timeline: [],
    state: { work: { goal_now: { text: '없음', by: 'none' } }, body: { me: { hp: '100/100', hunger: 80, bag: {} } }, world: { host: { in_world: false } } },
    recent: { ended: [], experience: { play_hours: 1.0, recent: [], by_goal: [] } },
  };
  assert.equal(isEndedAccountedInFourZone('gather:CopperOre:5', fzOrphan), false);
  const runOrphan = path.join(T, 'ended-orphan');
  fs.mkdirSync(path.join(runOrphan, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runOrphan, 'prompts', 's1', 'old.txt'), promptOf(flatWithEnded));
  fs.writeFileSync(path.join(runOrphan, 'prompts', 's1', 'new.txt'), promptOf(fzOrphan));
  const mOrphan = metrics({ run: runOrphan, stage: '4zone', allowUnmeasured: true });
  assert.equal(mOrphan.rule.coverage, 'fail', 'orphan ended row must fail rule.coverage');
  assert.ok(mOrphan.lost.some((x) => x.lost.startsWith('ended.')), JSON.stringify(mOrphan.lost));

  // 2) Normal step_end move (including an earlier step_end among two step_ends) -> coverage passes
  const fzMoved = structuredClone(fzOrphan);
  fzMoved.timeline = [
    { kind: 'step_end', ago_s: 12, step: 'gather CopperOre 5', outcome: 'completed', ended_counts: { do: 'gather', item: 'CopperOre', count: 5 } },
    { kind: 'step_end', ago_s: 2, step: 'craft CopperBar 2', outcome: 'completed' },
  ];
  assert.equal(isEndedAccountedInFourZone('gather:CopperOre:5', fzMoved), true);
  const runMoved = path.join(T, 'ended-moved');
  fs.mkdirSync(path.join(runMoved, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runMoved, 'prompts', 's1', 'old.txt'), promptOf(flatWithEnded));
  fs.writeFileSync(path.join(runMoved, 'prompts', 's1', 'new.txt'), promptOf(fzMoved));
  const mMoved = metrics({ run: runMoved, stage: '4zone', allowUnmeasured: true });
  assert.equal(mMoved.rule.coverage, 'pass', JSON.stringify(mMoved.lost));

  // 3) Same-goal replacement suppression: my_decision(set) + matching state.work.goal_now -> coverage passes
  const flatReplaced = structuredClone(flatWithEnded);
  flatReplaced.goal_now = { text: '구리 광석(CopperOre) 5개 모으기', by: 'llm', for_s: 2 };
  flatReplaced.why_ended = '다른 목표로 바뀜 · 방금';
  flatReplaced.experience.recent = ['방금 gather:CopperOre×5(다른 목표로 바뀜, 0분)'];
  const fzSuppressed = structuredClone(fzOrphan);
  fzSuppressed.timeline = [{ kind: 'my_decision', report: 10, ago_s: 2, decision: 'set', what: 'gather CopperOre 5', why: '계속 모음' }];
  fzSuppressed.state.work.goal_now = { text: '구리 광석(CopperOre) 5개 모으기', by: 'llm', for_s: 2 };
  assert.equal(isEndedAccountedInFourZone('gather:CopperOre:5', fzSuppressed), true);
  const runSupp = path.join(T, 'ended-suppressed');
  fs.mkdirSync(path.join(runSupp, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runSupp, 'prompts', 's1', 'old.txt'), promptOf(flatReplaced));
  fs.writeFileSync(path.join(runSupp, 'prompts', 's1', 'new.txt'), promptOf(fzSuppressed));
  const mSupp = metrics({ run: runSupp, stage: '4zone', allowUnmeasured: true });
  assert.equal(mSupp.rule.coverage, 'pass', JSON.stringify(mSupp.lost));
});

test('boundary check: pinned open-order chat slim cut, non-integer seq rejection, and cli.mjs boundary end-to-end', () => {
  const mkRep = ({ tl = [], recChat = [], chatMore = 0, recFights = [], recDowns = [] } = {}) => ({
    wake: { trigger: 'periodic', slim: chatMore > 0 ? true : undefined },
    timeline: tl,
    state: { work: { goal_now: { text: '없음', by: 'none' } }, body: { me: { hp: '100/100' } }, world: { host: { in_world: false } } },
    recent: {
      chat: recChat,
      ...(chatMore > 0 ? { chat_more: chatMore } : {}),
      fights: recFights,
      downs: recDowns,
    },
  });

  // 1) Pinned open-order chat (id 1) + recent tail (15..24) with 11..14 cut by slim (chat_more=4) -> MUST pass
  const prevPin = mkRep({
    recChat: [{ id: 1, ago_s: 600, who: 'Luminous', host: true, text: '열린 지시' }],
    tl: Array.from({ length: 14 }, (_, i) => ({ kind: 'chat', id: 11 + i, ago_s: 40 - i, who: 'Luminous', host: true, text: `m${11 + i}` })),
  });
  const nextPin = mkRep({
    recChat: [
      { id: 1, ago_s: 620, who: 'Luminous', host: true, text: '열린 지시' },
      ...Array.from({ length: 10 }, (_, i) => ({ id: 15 + i, ago_s: 50 - i, who: 'Luminous', host: true, text: `m${15 + i}` })),
    ],
    chatMore: 4,
    tl: [{ kind: 'chat', id: 25, ago_s: 1, who: 'Luminous', host: true, text: 'm25' }],
  });
  const rPinOk = checkTimelineBoundary(prevPin, nextPin);
  assert.equal(rPinOk.ok, true, `pinned chat slim cut must pass: ${JSON.stringify(rPinOk.violations)}`);

  // If chat_more is too small (3 < 4 missing), MUST fail
  const nextPinShort = structuredClone(nextPin);
  nextPinShort.recent.chat_more = 3;
  assert.equal(checkTimelineBoundary(prevPin, nextPinShort).ok, false, 'missing count exceeding chat_more must fail');

  // If the newest chat (id 24) is dropped even with large chat_more, MUST fail
  const nextPinNewestLost = structuredClone(nextPin);
  nextPinNewestLost.recent.chat = nextPinNewestLost.recent.chat.filter((c) => c.id !== 24);
  nextPinNewestLost.recent.chat_more = 10;
  assert.equal(checkTimelineBoundary(prevPin, nextPinNewestLost).ok, false, 'dropping newest chat id must fail even with chat_more');

  // 2) Non-integer seq=1.5 MUST be rejected with invalid_id
  const prevInt = mkRep({ tl: [{ kind: 'event', seq: 1, ago_s: 5, text: 'e1' }] });
  const nextFrac = mkRep({ tl: [{ kind: 'event', seq: 1.5, ago_s: 2, text: 'e1.5' }] });
  const rFrac = checkTimelineBoundary(prevInt, nextFrac);
  assert.equal(rFrac.ok, false);
  assert.ok(rFrac.violations.some((v) => v.source === 'event' && v.kind === 'invalid_id' && v.id === 1.5));

  // 3) cli.mjs boundary --run <dir> --player-log <file>
  const bRun = path.join(T, 'boundary-cli-run');
  fs.mkdirSync(path.join(bRun, 'scenes'), { recursive: true });
  const pLogEmpty = path.join(bRun, 'empty.log');
  fs.writeFileSync(pLogEmpty, '[AIPlayerSpike] t=1.0 [Claude] PLANNER: report #1 sent trigger=periodic\n');

  // 0 pairs -> MUST fail (exit 1)
  const cliZero = spawnSync(process.execPath, [CLI, 'boundary', '--run', bRun, '--player-log', pLogEmpty], { encoding: 'utf8' });
  assert.equal(cliZero.status, 1, '0 boundary pairs must fail');
  assert.match(cliZero.stdout, /0 consecutive accepted four-zone pairs/);

  // Write 4 scenes for claude: r1 (accepted) -> r2 (Lost/DROPPED) -> r3 (accepted, refusedAll host_said) -> r4 (accepted, chat rewound)
  const world = '1'.repeat(32);
  const mkSc = (rid, recvAt, report) => ({
    world,
    member: 'claude',
    name: 'Claude',
    report_id: rid,
    recvAt,
    trigger: report.wake.trigger,
    body: { report },
  });
  const rep1 = mkRep({ tl: [{ kind: 'chat', id: 10, ago_s: 5, who: 'Luminous', text: 'c10' }, { kind: 'event', seq: 1, ago_s: 4, text: 'e1' }] });
  // r2 was LOST (not accepted), so r3 still sees id 11 and rolls over id 10 from r1 without violating against r2
  const rep2Lost = mkRep({
    recChat: [{ id: 10, ago_s: 20, who: 'Luminous', text: 'c10' }],
    tl: [{ kind: 'chat', id: 11, ago_s: 3, who: 'Luminous', text: 'c11' }, { kind: 'event', seq: 2, ago_s: 2, text: 'e2' }],
  });
  const rep3Refused = mkRep({
    recChat: [{ id: 10, ago_s: 30, who: 'Luminous', text: 'c10' }],
    tl: [{ kind: 'chat', id: 11, ago_s: 13, who: 'Luminous', text: 'c11' }, { kind: 'event', seq: 2, ago_s: 12, text: 'e2' }],
  });
  rep3Refused.wake.trigger = 'host_said';
  // r4 comes after r3 refusedAll host_said: chat 11 rewinds into r4.timeline, while event seq advances to 3
  const rep4AfterRefused = mkRep({
    recChat: [{ id: 10, ago_s: 40, who: 'Luminous', text: 'c10' }],
    tl: [{ kind: 'chat', id: 11, ago_s: 23, who: 'Luminous', text: 'c11' }, { kind: 'event', seq: 3, ago_s: 1, text: 'e3' }],
  });
  writeJson(path.join(bRun, 'scenes', '01-claude-r1.json'), mkSc(1, 1000, rep1));
  writeJson(path.join(bRun, 'scenes', '02-claude-r2.json'), mkSc(2, 2000, rep2Lost));
  writeJson(path.join(bRun, 'scenes', '03-claude-r3.json'), mkSc(3, 3000, rep3Refused));
  writeJson(path.join(bRun, 'scenes', '04-claude-r4.json'), mkSc(4, 4000, rep4AfterRefused));
  const pLogGood = path.join(bRun, 'Player.log');
  fs.writeFileSync(pLogGood, [
    '[AIPlayerSpike] t=10.0 [Claude] PLANNER: report #1 sent trigger=periodic rev=1',
    '[AIPlayerSpike] t=11.0 [Claude] PLANNER: report #1 answer after 1.0s code=200 error=none body={}',
    '[AIPlayerSpike] t=20.0 [Claude] PLANNER: report #2 sent trigger=periodic rev=1',
    '[AIPlayerSpike] t=21.0 [Claude] PLANNER: report #2 answer after 1.0s code=200 error=none body={}',
    '[AIPlayerSpike] t=21.1 [Claude] PLANNER: report #2 answer DROPPED: stale',
    '[AIPlayerSpike] t=30.0 [Claude] PLANNER: report #3 sent trigger=host_said rev=1',
    '[AIPlayerSpike] t=31.0 [Claude] PLANNER: report #3 answer after 1.0s code=200 error=none body={}',
    "[AIPlayerSpike] t=31.1 [Claude] PLAN Claude: no step was taken for the host's request: asked again now (host_said)",
    '[AIPlayerSpike] t=40.0 [Claude] PLANNER: report #4 sent trigger=host_said rev=1',
    '[AIPlayerSpike] t=41.0 [Claude] PLANNER: report #4 answer after 1.0s code=200 error=none body={}',
  ].join('\n') + '\n');

  const bRes = checkRunBoundary({ run: bRun, playerLog: pLogGood });
  assert.equal(bRes.ok, true, JSON.stringify(bRes));
  assert.equal(bRes.pairs_checked, 3); // (r1,r2), (r1,r3), (r3,r4) — never (r2,r3)
  assert.equal(bRes.pairs.some((p) => p.prev_report_id === 2), false, 'lost report #2 must never serve as prev');
  assert.equal(bRes.pairs.find((p) => p.prev_report_id === 3 && p.next_report_id === 4)?.refused_all, true);

  const cliOk = spawnSync(process.execPath, [CLI, 'boundary', '--run', bRun, '--player-log', pLogGood], { encoding: 'utf8' });
  assert.equal(cliOk.status, 0, cliOk.stdout + cliOk.stderr);
});

test('Rec 2 blind fairness guards: 8..10 scene bounds on real 4zone blind-run, banned judge_model check, and cross-shape answer hint neutralization', async () => {
  const seats = seatsOf({}, VIA_OK);
  const quiet = () => {};
  const makeRunWithN = (tag, n) => {
    const rDir = path.join(T, `fair-${tag}`);
    const pDir = path.join(rDir, 'prompts-4zone');
    fs.mkdirSync(pDir, { recursive: true });
    const rows = [];
    for (let i = 1; i <= n; i++) {
      const id = `s${String(i).padStart(2, '0')}`;
      const dir = path.join(pDir, id);
      fs.mkdirSync(dir, { recursive: true });
      const oldTxt = promptText('OLD B', `이번 구간 보고(JSON):\n${JSON.stringify({ trigger: 'periodic', me: { hp: '100/100' } })}\n\n답은 JSON 하나만.`);
      const newTxt = promptText('NEW B', `이번 구간 보고(JSON):\n${JSON.stringify({ wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '100/100' } }, world: {} }, recent: {} })}\n\n답은 JSON 하나만.`);
      fs.writeFileSync(path.join(dir, 'old.txt'), oldTxt);
      fs.writeFileSync(path.join(dir, 'new.txt'), newTxt);
      rows.push({ id, comparable: true, origin_verified: true, sys_hash: { old: sysHashOf('OLD B'), new: sysHashOf('NEW B') }, prompt_sha: { old: sha256Text(oldTxt), new: sha256Text(newTxt) } });
    }
    const recPath = path.join(rDir, 'build-4zone.json');
    writeJson(recPath, { ok: true, stage: '4zone', prompts_dir: 'prompts-4zone', build_sig: `sig-${tag}`, rows });
    return { rDir, recPath };
  };

  const mockRealChat = async () => ({
    ok: true,
    text: JSON.stringify({
      decision: 'set',
      goal: { do: 'gather', item: 'Wood', count: 5 },
      why: 'timeline의 step_end와 state.work.host_orders 및 why_ended, last_decision을 확인함',
      say: 'host_orders_open과 recent_failures 보고 나무 캘게',
    }),
    ms: 1,
    detail: '',
  });
  mockRealChat.versions = async () => ({ 'claude-cli': '2.1.335', 'codex-cli': '0.167.0-alpha.4.1' });

  // 1) 4zone real (fake:false) rejects < 8 scenes and > 10 scenes, accepts 8 scenes
  const { rDir: r6, recPath: rec6 } = makeRunWithN('n6', 6);
  await assert.rejects(
    blindRun({ run: r6, runs: { claude: 1, gpt: 1 }, chat: mockRealChat, seats, fake: false, log: quiet, buildRecord: rec6 }),
    /8\.\.10 scenes/,
  );
  const { rDir: r11, recPath: rec11 } = makeRunWithN('n11', 11);
  await assert.rejects(
    blindRun({ run: r11, runs: { claude: 1, gpt: 1 }, chat: mockRealChat, seats, fake: false, log: quiet, buildRecord: rec11 }),
    /8\.\.10 scenes/,
  );
  const { rDir: r8, recPath: rec8 } = makeRunWithN('n8', 8);
  const ok8 = await blindRun({ run: r8, runs: { claude: 1, gpt: 1 }, chat: mockRealChat, seats, fake: false, log: quiet, buildRecord: rec8 });
  assert.equal(ok8.missing.length, 0);

  // 2) Cross-shape blind-pack neutralizes shape path hints in why/say while preserving decision/goal
  const neutralized = neutralizeShapeHints('timeline의 step_end, state.work.host_orders, why_ended, last_decision, recent_failures');
  assert.doesNotMatch(neutralized, /timeline|step_end|state\.work|why_ended|last_decision|recent_failures/);
  packMain({ run: r8, judges: 2 });
  const j1Md = fs.readFileSync(path.join(r8, 'pack', 'judge-J1.md'), 'utf8');
  assert.doesNotMatch(j1Md, /"why":"[^"]*(?:timeline|step_end|state\.work|why_ended|last_decision)/);
  assert.doesNotMatch(j1Md, /"say":"[^"]*(?:host_orders_open|recent_failures)/);
  assert.match(j1Md, /"decision":"set","goal":\{"do":"gather","item":"Wood","count":5\}/);
  assert.match(j1Md, /\[보고칸\]/);

  // 3) blind-read rejects banned judge_model (Gemini / Grok)
  fakeJudge({ run: r8, phase: 'main' });
  const jf1 = path.join(r8, 'pack', 'judged-J1.jsonl');
  const origLines = fs.readFileSync(jf1, 'utf8').trim().split('\n').map((l) => JSON.parse(l));
  // Allowed judge_model passes
  fs.writeFileSync(jf1, origLines.map((l) => JSON.stringify({ ...l, judge_model: 'claude-opus-4-6' })).join('\n') + '\n');
  assert.ok(readRun({ run: r8 }).result);
  // Banned Gemini fails
  fs.writeFileSync(jf1, origLines.map((l, i) => JSON.stringify({ ...l, ...(i === 0 ? { judge_model: 'gemini-2.5-pro' } : {}) })).join('\n') + '\n');
  assert.throws(() => readRun({ run: r8 }), /banned judge_model.*gemini/i);
  // Banned Grok fails
  fs.writeFileSync(jf1, origLines.map((l, i) => JSON.stringify({ ...l, ...(i === 0 ? { judge_model: 'grok-3' } : {}) })).join('\n') + '\n');
  assert.throws(() => readRun({ run: r8 }), /banned judge_model.*grok/i);
});

test('E2E dual 9-key wire payload -> scene-record -> pick -> build9b2 --stage 4zone --strict adoption', async (t) => {
  if (!HAS_KG) {
    t.skip(`KG data not present at ${KG}`);
    return;
  }
  const e2eRoot = path.join(T, 'e2e-dual-9key');
  const aiPlayers = path.join(e2eRoot, 'AIPlayers');
  const logsDir = path.join(e2eRoot, 'logs');
  const world = '2'.repeat(32);
  fs.mkdirSync(path.join(aiPlayers, world, 'claude'), { recursive: true });
  fs.mkdirSync(logsDir, { recursive: true });
  fs.writeFileSync(path.join(aiPlayers, world, 'claude', 'events.jsonl'), '');
  fs.writeFileSync(path.join(aiPlayers, world, 'claude', 'exp_state.json'), JSON.stringify({ play: 10, next: 1 }));
  fs.writeFileSync(path.join(aiPlayers, world, 'claude', 'known.json'), JSON.stringify({ version: 1, seenId: [], seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [], updated: 1 }));

  const treeDir = path.join(e2eRoot, 'tree-src');
  makeTree({ dest: treeDir, fromDir: REPO });
  const { loadTree, rebuildScene } = await import('../rebuild.mjs');
  const tree = await loadTree(treeDir, KG);

  const UNIX = 1794321000;
  const dualBody = {
    member: 'claude',
    world,
    report_id: 1,
    goal_rev: 1,
    report_unix: UNIX,
    report_unix_old: UNIX,
    report: {
      wake: { trigger: 'periodic' },
      timeline: [],
      state: { work: { goal_now: { text: '없음', by: 'none' } }, body: { me: { hp: '100/100', hunger: 80, bag: {} } }, world: { host: { in_world: false } } },
      recent: {},
    },
    report_old: {
      trigger: 'periodic',
      goal_now: { text: '없음', by: 'none' },
      me: { hp: '100/100', hunger: 80, bag: {} },
      host: { in_world: false },
      events: [],
      chat: [],
    },
    stock: { v: 2, scopes: { know: { label: '아는 상자 합(남의 몫 포함)', summed: 0, items: {}, unseen: [], noway: {} } }, outside_lines: [], stations: [], chests: [] },
    stock_old: { v: 2, scopes: { know: { label: '아는 상자 합(남의 몫 포함)', summed: 0, items: {}, unseen: [], noway: {} } }, outside_lines: [], stations: [], chests: [] },
    goal_facts: { v: 6, now: null, last: null, stopped: null, shown_fail_refs: [], plan_now: null, recent_first: null, last_decision: null, plan: [], latest_order_id: 0, orders: [] },
    goal_facts_old: { v: 5, now: null, last: null, stopped: null, plan_now: null, recent_first: null, last_decision: null, plan: [], latest_order_id: 0, orders: [] },
    events_facts: { v: 2, chat: [] },
    events_facts_old: { v: 1, events: [], chat: [] },
    gear_facts: { v: 2, hand: { item: '', slot: -1, wear: 'none', worn: false, broken: false }, worn: [], usable_picks: 1, broken_slots: [], has_damaged_gear: false, alert: { has: false, trigger: '', items: [] }, repair_station: { known: false, x: 0, y: 0, in_bag: false, in_base: false }, maintain_options: { shown: false, count: 0 }, maintenance: { has_pending: false, pending_kind: '', has_salvage: false, has_repair: false }, shortages: null, first_repair: { shown: false, field: '' } },
    gear_facts_old: { v: 2, hand: { item: '', slot: -1, wear: 'none', worn: false, broken: false }, worn: [], usable_picks: 1, broken_slots: [], has_damaged_gear: false, alert: { has: false, trigger: '', items: [] }, repair_station: { known: false, x: 0, y: 0, in_bag: false, in_base: false }, maintain_options: { shown: false, count: 0 }, maintenance: { has_pending: false, pending_kind: '', has_salvage: false, has_repair: false }, shortages: null, first_repair: { shown: false, field: '' } },
    vitals_facts: { v: 1, hp: { now: 100, max: 100 }, tile: [0, 0], can_recover_grave: false, fights: [], downs: [], losses: [], open_requests: [] },
    vitals_facts_old: { v: 1, hp: { now: 100, max: 100 }, tile: [0, 0], can_recover_grave: false, fights: [], downs: [], losses: [], open_requests: [] },
    world_facts: { v: 5, smelt: { has_alert: false, has_overlap: false, has_deferred: false, unknown_count: 0, stations: [] }, cook: { has_output: false }, food: { hunger: 80 }, farm: { has_work: false }, experience: { recent: [] } },
    world_facts_old: { v: 4, smelt: { has_alert: false, has_overlap: false, has_deferred: false, unknown_count: 0, stations: [] }, cook: { has_output: false }, food: { hunger: 80 }, farm: { has_work: false }, experience: { recent: [] } },
    obs_facts: { v: 1, suppressed_craft_items: [] },
    obs_facts_old: { v: 1, suppressed_craft_items: [] },
  };

  // Record via real scene-record.mjs
  const rec = createSceneRecord({ logsDir, cfg: { sceneRecord: true }, here: path.join(REPO, 'Tools', 'ai-bridge'), gameDir: KG, game: tree.game, warn: () => {} });
  const scenesDir = path.join(logsDir, 'scenes');
  const tmpRun = path.join(e2eRoot, 'run');
  // Precompute exact origin output on tree so recorded scene matches origin rebuild byte-for-byte
  await rec.write({
    body: dualBody,
    recvAt: UNIX * 1000,
    member: 'claude',
    name: 'Claude',
    ctx: null,
    joinEnd: false,
    memTime: false,
    memoryIndex: false,
    select: { on: true, switches: { cut: true, facts: true, brief: true }, recall: false, hostName: '', log: { on: true, switches: { cut: true, facts: true, brief: true } } },
    blocks: { index: '', pf: '', front: '', lastjoin: '', failCarried: '', searchNote: '이번 판단에는 기억 찾아보기(recall)를 쓸 수 없다.', lasting: '', resultChain: '' },
    out: { brief: '', turn: '', sys_hash: '' },
  });
  const writtenFiles = fs.readdirSync(scenesDir).filter((f) => f.endsWith('.json'));
  assert.equal(writtenFiles.length, 1, 'scene-record must write dual 9-key scene file');
  const scPath = path.join(scenesDir, writtenFiles[0]);
  const recordedSc = readJson(scPath);
  for (const k of ['report_old', 'report_unix_old', 'stock_old', 'goal_facts_old', 'events_facts_old', 'gear_facts_old', 'vitals_facts_old', 'world_facts_old', 'obs_facts_old']) {
    assert.ok(recordedSc.body[k] != null, `scene-record must preserve dual key ${k}`);
  }
  recordedSc.bridge = { ...recordedSc.bridge, dirty: false };
  writeJson(scPath, recordedSc);

  pick({ scenes: scenesDir, aiplayers: aiPlayers, kg: KG, out: tmpRun });
  fs.cpSync(treeDir, path.join(tmpRun, 'tree-old'), { recursive: true });
  fs.cpSync(treeDir, path.join(tmpRun, 'tree-new'), { recursive: true });
  const pickedId = path.basename(writtenFiles[0], '.json');
  const pickedPath = path.join(tmpRun, 'scenes', `${pickedId}.json`);
  const pickedSc = readJson(pickedPath);
  const rb = await rebuildScene(tree, tmpRun, pickedId, pickedSc, 'new', { rebuildIndex: true });
  pickedSc.out = { brief: rb.brief, turn: rb.turn, sys_hash: rb.sys_hash };
  writeJson(pickedPath, pickedSc);

  const built = await build9b2(tmpRun, { stage: '4zone', identity: false, strict: true });
  assert.equal(built.ok, true, `E2E dual 9-key strict 4zone build must pass: ${JSON.stringify(built.uncomparable_scenes)}`);
  assert.equal(built.compared, 1);
  assert.equal(built.uncomparable, 0);
  assert.deepEqual(built.rows[0].shape, { old: 'flat', new: 'four_zone' });
  assert.equal(built.rows[0].origin_verified, true);
  assert.equal(hasMixedFourZoneKeys(dualBody.report), false);
});

test('report-shape: coop_event projects to canonical flat and counts/checks seq in checkTimelineBoundary', () => {
  const prev = structuredClone(EXAMPLE_4Z);
  prev.timeline = [
    { kind: 'coop_event', seq: 20, ago_s: 3, id: 'c1', text: '[c1] Claude의 동행 요청' },
  ];
  const proj = toCanonicalFlat(prev);
  assert.equal(proj.flat.coop_event, '[c1] Claude의 동행 요청');
  assert.equal(proj.at.coop_event, 'timeline[kind=coop_event]');

  const next = structuredClone(EXAMPLE_4Z);
  next.timeline = [
    { kind: 'coop_event', seq: 21, ago_s: 1, id: 'c1', text: '[c1] Grok 참여' },
  ];
  const okRes = checkTimelineBoundary(prev, next);
  assert.equal(okRes.ok, true, JSON.stringify(okRes.violations));
  assert.equal(okRes.checked.coop_event, 2);

  const dup = structuredClone(next);
  dup.timeline.push({ kind: 'coop_event', seq: 20, ago_s: 0, id: 'c1', text: 'dup' });
  const dupRes = checkTimelineBoundary(prev, dup);
  assert.equal(dupRes.ok, false);
  assert.ok(dupRes.violations.some((v) => v.source === 'coop_event' && v.kind === 'reappeared_in_next_timeline' && v.id === 20));
});
