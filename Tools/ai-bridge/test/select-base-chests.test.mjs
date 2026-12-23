// select-base-chests.test.mjs — offline tests for base chest LOD 0/1, chest-role folding,
// single-attribution quantities, pinned items/tiles, gates, JustLooked tail preservation,
// direct-take chest annotation, and NoWay invariance.
// Run: node Tools/ai-bridge/test/select-base-chests.test.mjs
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { baseChestLod, formatBaseChests, FOLD_MIN_KINDS, LOD1_TRIGGERS, BASE_CHEST_DO } from '../select-base-chests.mjs';
import { createSelector, readSideBundle } from '../select.mjs';
import { cutReport, BIG_CHARS } from '../select-report.mjs';
import { retrieve, viewForCall, loadTable } from '../select-retrieve.mjs';
import { assemble } from '../assemble.mjs';
import { createItemNames } from '../item-names.mjs';
import { findGame } from '../memory.mjs';
import * as kg from '../../knowledge/kg.mjs';
import { goalFacts, eventsFrom } from './report-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => {
  checks++;
  if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); }
  else console.log(`  [OK] ${what}`);
};

const briefRaw = fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8')
  .replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, '$1')
  .replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, '');
const { game } = findGame();

// Helper: build a structured v2 body.stock + report pair with base_lines
function makeBaseScenario({ trigger = 'periodic', slim = true, standing = '', now = { do: 'explore', item: '', count: 0, mode: '', slot: -1 }, plan = [], hostOrder = null, chests = [], noway = [], unseen = [], targeted = [], baseLineIndex = 1 } = {}) {
  const scopeItems = {};
  for (const c of chests) {
    if (c.base === 'base' && c.opened && !c.noway && c.items) {
      for (const [k, v] of Object.entries(c.items)) {
        if (v > 0) scopeItems[k] = (scopeItems[k] || 0) + v;
      }
    }
  }
  const head = `공용 상자 ${chests.length}개(0초 전 읽음 · 남은 칸 42)`;
  const tail = unseen.length ? ` · 안을 모르는 상자 ${unseen.length}개((${unseen[0].at.join(',')}))` : '';
  const itemsStr = Object.keys(scopeItems).sort().map((k) => `${k} ${scopeItems[k]}`).join('·') || '없음';
  const sumLine = `${head}: 본 기지 상자 합(상자 ${chests.filter((c) => c.opened && !c.noway).length}개) ${itemsStr}${tail}`;
  const baseArr = ['본 기지 상자 1개: 18칸 중 0칸 참(0%) · 빈칸 18 · 통째로 빈 상자 1개'];
  while (baseArr.length < baseLineIndex) baseArr.push('CopperAnvil 1개: station:CopperAnvil@1,1 바로 씀');
  baseArr.push(sumLine);
  if (noway.length) baseArr.push(`가는 길 없는 상자 1개: chest:InventoryChest@${noway[0].at.join(',')}`);
  const report = {
    wake: { trigger, ...(slim ? { slim: true } : {}) },
    timeline: hostOrder ? [{ kind: 'chat', id: 1, who: 'Host', host: true, to_me: true, ago_s: 2, text: hostOrder }] : [],
    state: {
      work: {
        goal_now: { text: now ? `${now.do} ${now.item || ''}`.trim() : '없음', by: now ? 'me' : 'none' },
        ...(hostOrder ? { host_orders: [{ id: 1, text: hostOrder, ago_s: 2, state: '받음', active: true }] } : {}),
      },
      body: { me: { hp: '100/100', hunger: 80, tile: standing ? '0,0' : '80,80', bag: { Wood: 5, WallDirtBlock: 100 } } },
      world: { team: { base: baseArr }, chests: [], places: [], can_do: {} },
    },
    recent: {},
  };
  const stock = {
    v: 2,
    standing,
    base_lines: [{ base: 'base', line: baseLineIndex, head, tail }],
    base_bounds: [{ id: 'base', x: 0, y: 0, r: 20, boxes: [] }],
    targeted,
    scopes: {
      know: { label: '아는 상자 합(남의 몫 포함)', summed: chests.filter((c) => c.opened && !c.noway).length, items: { ...scopeItems }, unseen, noway },
      'base:base': { label: '본 기지 상자 합', summed: chests.filter((c) => c.opened && !c.noway).length, stale: false, items: { ...scopeItems }, unseen, noway },
    },
    outside_lines: [],
    stations: [],
    chests,
    ...(noway.length ? { noway_shown: { base: noway.map((x) => x.at), chests: [] } } : {}),
  };
  const gf = goalFacts({
    now,
    plan,
    latest_order_id: hostOrder ? 1 : 0,
    orders: hostOrder ? [{ id: 1, state: '받음', text: hostOrder, is_cmd: false, ago_s: 2, unix: 0, goal: null }] : [],
  });
  const body = { report_id: 1, goal_rev: 1, report, stock, goal_facts: gf, events_facts: eventsFrom(report) };
  return { report, stock, gf, body, head, tail, sumLine, scopeItems };
}

console.log('SBC1. baseChestLod triggers, slim invariance, standing, goal.now, plan next/held/left');
{
  const briefLine10 = fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8').split('\n')[9];
  const all16Present = [...LOD1_TRIGGERS].every((t) => briefLine10.includes(t));
  ok(LOD1_TRIGGERS.size === 16 && all16Present, 'LOD1_TRIGGERS matches all 16 decision triggers in brief.md:10');

  const awaySide = (over = {}) => readSideBundle({
    stock: { v: 2, standing: over.standing ?? '', scopes: { know: { label: 'k', items: {}, unseen: [], noway: [] } }, outside_lines: [], stations: [], chests: [] },
    goal_facts: goalFacts({ now: over.now === undefined ? { do: 'explore', item: '', count: 0, mode: '', slot: -1 } : over.now, plan: over.plan || [] }),
  });

  // LOD 0 while away on non-base work with slim:true AND slim:false
  for (const trig of ['periodic', 'fight_end', 'low_hp', 'low_hunger', 'rare_find']) {
    ok(baseChestLod({ wake: { trigger: trig, slim: true } }, awaySide()) === 0
      && baseChestLod({ wake: { trigger: trig, slim: false } }, awaySide()) === 0,
      `LOD 0 on ${trig} away (slim:true and slim:false identical)`);
  }
  // LOD 1 on all 16 decision triggers
  ok([...LOD1_TRIGGERS].every((t) => baseChestLod({ wake: { trigger: t, slim: true } }, awaySide()) === 1),
    'LOD 1 on all 16 LOD1_TRIGGERS even when away and slim:true');
  // LOD 1 when goal is null or do === "none" or goal_facts unknown
  ok(baseChestLod({ wake: { trigger: 'periodic' } }, awaySide({ now: null })) === 1
    && baseChestLod({ wake: { trigger: 'periodic' } }, awaySide({ now: { do: 'none', item: '', count: 0, mode: '', slot: -1 } })) === 1
    && baseChestLod({ wake: { trigger: 'periodic' } }, readSideBundle({ stock: { v: 2, standing: '', scopes: { know: { label: 'k', items: {}, unseen: [], noway: [] } }, outside_lines: [], stations: [], chests: [] } })) === 1,
    'LOD 1 when goal.now is null, do is none, or goal_facts unknown');
  // LOD 1 when standing inside base
  ok(baseChestLod({ wake: { trigger: 'periodic' } }, awaySide({ standing: 'base' })) === 1
    && baseChestLod({ wake: { trigger: 'periodic' } }, awaySide({ standing: 'tile:200,0' })) === 1,
    'LOD 1 when standing in main base or outpost');
  // LOD 1 when now.do is base/chest work, or plan next (NOT held/left) is base/chest work
  ok([...BASE_CHEST_DO].every((d) => baseChestLod({ wake: { trigger: 'periodic' } }, awaySide({ now: { do: d, item: '', count: 0, mode: '', slot: -1 } })) === 1),
    'LOD 1 when goal.now.do is any BASE_CHEST_DO');
  ok(baseChestLod({ wake: { trigger: 'periodic' } }, awaySide({ plan: [{ do: 'craft', item: 'CopperHelm', count: 1, count_is: 'total', mode: '', slot: -1, at: 'next' }] })) === 1
    && baseChestLod({ wake: { trigger: 'periodic' } }, awaySide({ plan: [{ do: 'craft', item: 'CopperHelm', count: 1, count_is: 'total', mode: '', slot: -1, at: 'held' }] })) === 0
    && baseChestLod({ wake: { trigger: 'periodic' } }, awaySide({ plan: [{ do: 'craft', item: 'CopperHelm', count: 1, count_is: 'total', mode: '', slot: -1, at: 'left' }] })) === 0,
    'LOD 1 checks plan at==="next" only (ignores held and left)');
}

console.log('SBC2. formatBaseChests LOD 0, LOD 1 role folding, single attribution, pins, gates, warnings');
{
  const fakeGame = game || {
    byName: new Map([['CopperWorkbench', 'o:1'], ['Furnace', 'o:2']]),
    nodes: {
      'o:1': { id: 1, name: 'CopperWorkbench', ko: '구리 작업대', role: ['station'] },
      'o:2': { id: 2, name: 'Furnace', ko: '용광로', role: ['station'] },
    },
  };
  const baseChests = [
    { key: 'chest:InventoryChest@1,0', id: 'InventoryChest', x: 1, y: 0, base: 'base', opened: true, free: 5, slots: 18, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'groups', groups: ['mineral'], tag: '[광물]' }, items: { CopperOre: 71, CopperBar: 34 } },
    { key: 'chest:InventoryChest@2,0', id: 'InventoryChest', x: 2, y: 0, base: 'base', opened: true, free: 2, slots: 18, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'groups', groups: ['food'], tag: '[음식]' }, items: { Mushroom: 79, HeartBerry: 9, CookedSoup: 78, CookedPudding: 59, CookedSalad: 2, CookedSteak: 2, CookedCheese: 2, LarvaMeat: 2, CookiesAndMilk: 174, GlowingTulipFlower: 63 } },
    { key: 'chest:InventoryChest@3,0', id: 'InventoryChest', x: 3, y: 0, base: 'base', opened: true, free: 8, slots: 18, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'keep', groups: [], tag: '[뺌]' }, items: { Wood: 500 } },
    { key: 'chest:InventoryChest@4,0', id: 'InventoryChest', x: 4, y: 0, base: 'base', opened: true, free: 6, slots: 18, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'groups', groups: ['block'], tag: '[블록]' }, items: { WallDirtBlock: 883, WallClayBlock: 191, WallStoneBlock: 213 } },
    { key: 'chest:InventoryChest@5,0', id: 'InventoryChest', x: 5, y: 0, base: 'base', opened: true, free: 4, slots: 18, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'groups', groups: ['gear', 'placeable'], tag: '[장비·설치물]' }, items: { CopperWorkbench: 1, Furnace: 2, WoodBridge: 6, CopperSword: 2, Wood: 82 } },
    { key: 'chest:InventoryChest@6,0', id: 'InventoryChest', x: 6, y: 0, base: 'base', opened: true, free: 9, slots: 18, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'unused', groups: [], tag: '[안 씀]' }, items: { PeasantHelm: 2, WoodHelm: 3, CopperSword: 1 } },
    { key: 'chest:InventoryChest@7,0', id: 'InventoryChest', x: 7, y: 0, base: 'base', opened: true, free: 3, slots: 18, opened_unix: 100, noway: true, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'groups', groups: ['material'], tag: '[재료]' }, items: { Slime: 20 } },
  ];

  // LOD 0: periodic away -> 1-line summary, unseen tail and NoWay row preserved
  const sc0 = makeBaseScenario({ trigger: 'periodic', slim: true, standing: '', chests: baseChests, noway: [{ at: [7, 0], items: { Slime: 20 } }], unseen: [{ at: [8, 0], base: 'base' }] });
  const side0 = readSideBundle(sc0.body, sc0.report);
  const res0 = formatBaseChests(sc0.report, { side: side0, game: fakeGame, search: { seeds: [], lack: [] }, sw: { cut: true, facts: true }, canRecall: true });
  const line0 = res0.report.state.world.team.base[1];
  const nowayLine0 = res0.report.state.world.team.base[2];
  ok(res0.applied && res0.lod === 0 && res0.changed === 1
    && line0 === `${sc0.head}: 총 ${Object.keys(sc0.scopeItems).length}종 — 상세는 recall로 조회${sc0.tail}`
    && nowayLine0 === '가는 길 없는 상자 1개: chest:InventoryChest@7,0',
    'LOD 0 replaces only base_lines index with 1-line summary and preserves unseen tail and NoWay row', line0);

  // Gates: canRecall=false, sw.facts=false, sw.cut=false, game=null -> noop
  for (const [label, opts] of [
    ['canRecall=false', { side: side0, game: fakeGame, search: { seeds: [], lack: [] }, sw: { cut: true, facts: true }, canRecall: false }],
    ['sw.facts=false', { side: side0, game: fakeGame, search: { seeds: [], lack: [] }, sw: { cut: true, facts: false }, canRecall: true }],
    ['sw.cut=false', { side: side0, game: fakeGame, search: { seeds: [], lack: [] }, sw: { cut: false, facts: true }, canRecall: true }],
    ['game=null', { side: side0, game: null, search: { seeds: [], lack: [] }, sw: { cut: true, facts: true }, canRecall: true }],
  ]) {
    const r = formatBaseChests(sc0.report, opts);
    ok(!r.applied && r.report === sc0.report, `gate off (${label}): returns report unchanged`);
  }

  // LOD 1: standing in base -> EXPAND (mineral, ALL 10 foods without subcap, keep), FOLDABLE ([블록], compound [장비·설치물] with station highlight), UNUSED ([안 씀]), pinned item & pinned tile, ZERO double-counting!
  // Note: Wood appears in both [뺌] (500) and [장비·설치물] (82) -> shown ONCE as Wood 582 in EXPAND, NOT counted in [장비·설치물].
  // CopperSword appears in [장비·설치물] (2) and [안 씀] (1) -> attributed ONCE to [장비·설치물] with total 3 (zero double-counting).
  // WallClayBlock is pinned via search.lack -> promoted to 관련 보유: WallClayBlock 191, excluded from [블록] summary (only 2종 remain: WallDirtBlock 883 + WallStoneBlock 213 = 1096점).
  const sc1 = makeBaseScenario({ trigger: 'periodic', slim: true, standing: 'base', chests: baseChests, targeted: [[5, 0]] });
  const side1 = readSideBundle(sc1.body, sc1.report);
  const res1 = formatBaseChests(sc1.report, { side: side1, game: fakeGame, search: { seeds: [], lack: ['WallClayBlock'] }, sw: { cut: true, facts: true }, canRecall: true });
  const line1 = res1.report.state.world.team.base[1];
  ok(res1.applied && res1.lod === 1 && res1.changed === 1
    && line1.includes('CopperOre 71') && line1.includes('Wood 582')
    && line1.includes('CookedSoup 78') && line1.includes('GlowingTulipFlower 63') // all 10 foods kept, no food subcap
    && line1.includes('관련 보유: WallClayBlock 191')
    && line1.includes('[블록] 2종(1096점) — recall 조회')
    && line1.includes('[장비·설치물] 4종(12점, 제작대: CopperWorkbench 1·Furnace 2) — recall 조회')
    && line1.includes('[안 씀] 2종(5점) — recall 조회')
    && line1.includes('지목 상자 chest:InventoryChest@5,0 빈 칸 4/18')
    && !line1.includes('WallDirtBlock') && !line1.includes('PeasantHelm'),
    'LOD 1 folds by chest role with zero double-counting, compound [장비·설치물], station highlight, food kept intact, and pins', line1);

  // Threshold check: <= 30 kinds and 0 UNUSED chests -> keeps original line unchanged
  const smallChests = baseChests.filter((c) => c.role.kind !== 'unused' && !c.noway);
  const scSmall = makeBaseScenario({ trigger: 'host_said', slim: false, standing: 'base', chests: smallChests });
  const resSmall = formatBaseChests(scSmall.report, { side: readSideBundle(scSmall.body, scSmall.report), game: fakeGame, search: { seeds: [], lack: [] }, sw: { cut: true, facts: true }, canRecall: true });
  ok(resSmall.applied && resSmall.lod === 1 && resSmall.changed === 0 && resSmall.report.state.world.team.base[1] === scSmall.sumLine,
    `LOD 1 with <= ${FOLD_MIN_KINDS} kinds and 0 UNUSED chests preserves original line`);

  // Warnings: base_lines head mismatch & item sum mismatch preserve original line and record warning
  const scBadHead = makeBaseScenario({ trigger: 'host_said', standing: 'base', chests: baseChests });
  scBadHead.stock.base_lines[0].head = 'WRONG HEAD';
  const resBadHead = formatBaseChests(scBadHead.report, { side: readSideBundle(scBadHead.body, scBadHead.report), game: fakeGame, search: { seeds: [], lack: [] }, sw: { cut: true, facts: true }, canRecall: true });
  ok(resBadHead.changed === 0 && resBadHead.warns.some((w) => w.includes('base_lines mismatch')) && resBadHead.report.state.world.team.base[1] === scBadHead.sumLine,
    'base_lines head mismatch logs warning and preserves original line');

  const scBadSum = makeBaseScenario({ trigger: 'host_said', standing: 'base', chests: baseChests });
  scBadSum.stock.scopes['base:base'].items.CopperOre = 999;
  const resBadSum = formatBaseChests(scBadSum.report, { side: readSideBundle(scBadSum.body, scBadSum.report), game: fakeGame, search: { seeds: [], lack: [] }, sw: { cut: true, facts: true }, canRecall: true });
  ok(resBadSum.changed === 0 && resBadSum.warns.some((w) => w.includes('item sum mismatch')) && resBadSum.report.state.world.team.base[1] === scBadSum.sumLine,
    'LOD 1 item sum mismatch logs warning and preserves original line');

  // R-1: multi-outpost with noway mixed -> independent sameItemTotals and folding per base
  {
    const multiBaseChests = [
      // main base: 3 chests (mineral + unused + noway) -> folds UNUSED while ignoring noway in sameItemTotals
      { key: 'chest:InventoryChest@1,0', id: 'InventoryChest', x: 1, y: 0, base: 'base', opened: true, free: 5, slots: 18, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'groups', groups: ['mineral'], tag: '[광물]' }, items: { CopperOre: 20 } },
      { key: 'chest:InventoryChest@2,0', id: 'InventoryChest', x: 2, y: 0, base: 'base', opened: true, free: 5, slots: 18, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'unused', groups: [], tag: '[안 씀]' }, items: { WoodHelm: 2 } },
      { key: 'chest:InventoryChest@3,0', id: 'InventoryChest', x: 3, y: 0, base: 'base', opened: true, free: 5, slots: 18, opened_unix: 100, noway: true, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'groups', groups: ['material'], tag: '[재료]' }, items: { Slime: 9 } },
      // outpost 1: unroled + noway -> <= 30 kinds, 0 unused -> preserves original line without mismatch warning
      { key: 'chest:InventoryChest@100,0', id: 'InventoryChest', x: 100, y: 0, base: 'tile:100,0', opened: true, free: 10, slots: 18, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'none', groups: [], tag: '' }, items: { Wood: 50 } },
      { key: 'chest:InventoryChest@101,0', id: 'InventoryChest', x: 101, y: 0, base: 'tile:100,0', opened: true, free: 10, slots: 18, opened_unix: 100, noway: true, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'none', groups: [], tag: '' }, items: { Stone: 15 } },
      // outpost 2: scope mismatch on one outpost only -> warns for tile:200,0 without breaking main base folding
      { key: 'chest:InventoryChest@200,0', id: 'InventoryChest', x: 200, y: 0, base: 'tile:200,0', opened: true, free: 10, slots: 18, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: true, prompt_visible: true, role: { kind: 'none', groups: [], tag: '' }, items: { Coal: 12 } },
    ];
    const hMain = '[본 기지] 공용 상자 3개(0초 전 읽음 · 남은 칸 10)';
    const hOut1 = '[전초기지 tile:100,0] 공용 상자 2개(0초 전 읽음 · 남은 칸 10)';
    const hOut2 = '[전초기지 tile:200,0] 공용 상자 1개(5분 전 읽음 · 남은 칸 10)';
    const lMain = `${hMain}: 본 기지 상자 합(상자 2개) CopperOre 20·WoodHelm 2`;
    const lOut1 = `${hOut1}: 전초기지 tile:100,0 상자 합(상자 1개) Wood 50`;
    const lOut2 = `${hOut2}: 전초기지 tile:200,0 상자 합(상자 1개) Coal 99`;
    const repM = {
      wake: { trigger: 'host_said' },
      timeline: [],
      state: {
        work: { goal_now: { text: '없음', by: 'none' } },
        body: { me: { hp: '100/100', hunger: 80, tile: '0,0', bag: {} } },
        world: { team: { base: ['본 기지 상자 3개: 54칸 중 30칸 참(56%) · 빈칸 24', lMain, '가는 길 없는 상자 1개: chest:InventoryChest@3,0', lOut1, lOut2] }, chests: [], places: [], can_do: {} },
      },
      recent: {},
    };
    const stM = {
      v: 2,
      standing: 'base',
      base_lines: [
        { base: 'base', line: 1, head: hMain, tail: '' },
        { base: 'tile:100,0', line: 3, head: hOut1, tail: '' },
        { base: 'tile:200,0', line: 4, head: hOut2, tail: '' },
      ],
      base_bounds: [],
      targeted: [],
      scopes: {
        know: { label: '아는 상자 합(남의 몫 포함)', summed: 4, items: { CopperOre: 20, WoodHelm: 2, Wood: 50, Coal: 99 }, unseen: [], noway: [{ at: [3, 0], items: { Slime: 9 } }, { at: [101, 0], items: { Stone: 15 } }] },
        'base:base': { label: '본 기지 상자 합', summed: 2, stale: false, items: { CopperOre: 20, WoodHelm: 2 }, unseen: [], noway: [{ at: [3, 0], items: { Slime: 9 } }] },
        'base:tile:100,0': { label: '전초기지 tile:100,0 상자 합', summed: 1, stale: false, items: { Wood: 50 }, unseen: [], noway: [{ at: [101, 0], items: { Stone: 15 } }] },
        'base:tile:200,0': { label: '전초기지 tile:200,0 상자 합', summed: 1, stale: true, items: { Coal: 99 }, unseen: [], noway: [] },
      },
      outside_lines: [],
      stations: [],
      chests: multiBaseChests,
    };
    const resM = formatBaseChests(repM, {
      side: readSideBundle({ stock: stM, goal_facts: goalFacts({ now: null }), events_facts: eventsFrom(repM) }, repM),
      game: fakeGame, search: { seeds: [], lack: [] }, sw: { cut: true, facts: true }, canRecall: true,
    });
    ok(resM.applied && resM.changed === 1
      && resM.report.state.world.team.base[1].includes('[안 씀] 1종(2점) — recall 조회')
      && resM.report.state.world.team.base[2] === '가는 길 없는 상자 1개: chest:InventoryChest@3,0'
      && resM.report.state.world.team.base[3] === lOut1
      && resM.report.state.world.team.base[4] === lOut2
      && resM.warns.length === 1 && resM.warns[0].includes('tile:200,0'),
      'multi-outpost with noway isolates sum mismatch per base while folding main base and preserving noway/unfolded outpost',
      JSON.stringify({ warns: resM.warns, base: resM.report.state.world.team.base }));
  }

  // R-3: select-report.mjs preserves "방금 열어 본 상자:" tail when state.world.chests is cut
  const longChests = Array.from({ length: 20 }, (_, i) => `InventoryChest (${10 + i * 5},0) ${10 + i * 5}칸: 1분 전에 열었을 때 빈 칸 5/18, 든 것 WallDirtBlock 100, WallClayBlock 50, Wood 20, CopperOre 10, TinOre 5, IronOre 3, GoldOre 2`);
  const jlTail = '방금 열어 본 상자: InventoryChest (99,99) 99칸: 2초 전에 열었을 때 빈 칸 12/18, 든 것 CopperBar 4';
  longChests.push(jlTail);
  const cutRep = { state: { work: {}, body: { me: {} }, world: { chests: longChests } } };
  ok(JSON.stringify(longChests).length > BIG_CHARS, 'test chests list exceeds BIG_CHARS');
  const cutRes = cutReport(cutRep);
  ok(cutRes.cuts.some((c) => c.id === 'chests') && cutRes.report.state.world.chests.includes(jlTail),
    'select-report.mjs preserves "방금 열어 본 상자:" tail line when state.world.chests is cut');

  // SALV-D5: [안 씀] chest saturation reporting (non-saturated <80%, saturated >=80% and 0 free, empty unusedIds full chest, null free/slots unknown)
  {
    const runUnused = (chests) => {
      const sc = makeBaseScenario({ trigger: 'host_said', standing: 'base', chests });
      const res = formatBaseChests(sc.report, { side: readSideBundle(sc.body, sc.report), game: fakeGame, search: { seeds: [], lack: [] }, sw: { cut: true, facts: true }, canRecall: true });
      return res.report.state.world.team.base[1];
    };
    const mkChest = (x, role, items, free, slots) => ({
      key: `chest:InventoryChest@${x},0`, id: 'InventoryChest', x, y: 0, base: 'base', opened: true,
      free, slots, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true,
      role, items,
    });
    const mineral = mkChest(1, { kind: 'groups', groups: ['mineral'], tag: '[광물]' }, { CopperOre: 10 }, 10, 18);
    const unusedRole = { kind: 'unused', groups: [], tag: '[안 씀]' };

    // <80%: 4/18 free (77.8%) -> byte-identical non-saturated output
    const lineBelow = runUnused([mineral, mkChest(2, unusedRole, { WoodHelm: 2, PeasantHelm: 1 }, 4, 18)]);
    ok(lineBelow.includes('[안 씀] 2종(3점) — recall 조회') && !lineBelow.includes('포화'),
      'SALV-D5: <80% unused chest (4/18 free) keeps byte-identical non-saturated output', lineBelow);

    // >=80%: exact 80% (4/20 free) and 0/18 free -> saturated with salvage hint
    const lineExact80 = runUnused([mineral, mkChest(2, unusedRole, { WoodHelm: 2, PeasantHelm: 1 }, 4, 20)]);
    ok(lineExact80.includes('[안 씀] 2종(3점, 빈칸 4/20 · 포화 — 분해 가능한 장비가 있으면 maintain salvage from:"unused"로 일괄 분해 정리 가능) — recall 조회'),
      'SALV-D5: exact 80% unused chest (4/20 free) emits saturated line with salvage hint', lineExact80);

    const lineZeroFree = runUnused([mineral, mkChest(2, unusedRole, { WoodHelm: 18 }, 0, 18)]);
    ok(lineZeroFree.includes('[안 씀] 1종(18점, 빈칸 0/18 · 포화 — 분해 가능한 장비가 있으면 maintain salvage from:"unused"로 일괄 분해 정리 가능) — recall 조회'),
      'SALV-D5: 0/18 free unused chest emits saturated line with salvage hint', lineZeroFree);

    // unusedIds === 0 (all items already attributed to EXPAND chest) + full unused chest (0/18) -> still emits saturated!
    const lineEmptyIdsFull = runUnused([
      mkChest(1, { kind: 'groups', groups: ['mineral'], tag: '[광물]' }, { CopperOre: 10, WoodHelm: 1 }, 10, 18),
      mkChest(2, unusedRole, { WoodHelm: 18 }, 0, 18),
    ]);
    ok(lineEmptyIdsFull.includes('[안 씀] 빈칸 0/18 · 포화 — 분해 가능한 장비가 있으면 maintain salvage from:"unused"로 일괄 분해 정리 가능') && !lineEmptyIdsFull.includes('[안 씀] 0종'),
      'SALV-D5: saturated unused chest with unusedIds.length === 0 still emits saturated line', lineEmptyIdsFull);

    // unusedIds === 0 + non-saturated -> byte-identical [안 씀] 0종
    const lineEmptyIdsOk = runUnused([
      mkChest(1, { kind: 'groups', groups: ['mineral'], tag: '[광물]' }, { CopperOre: 10, WoodHelm: 1 }, 10, 18),
      mkChest(2, unusedRole, { WoodHelm: 1 }, 17, 18),
    ]);
    ok(lineEmptyIdsOk.includes('[안 씀] 0종') && !lineEmptyIdsOk.includes('포화'),
      'SALV-D5: non-saturated unused chest with unusedIds.length === 0 keeps [안 씀] 0종', lineEmptyIdsOk);

    // free == null or slots == null must NOT be treated as 0
    const lineNullFree = runUnused([mineral, mkChest(2, unusedRole, { WoodHelm: 3 }, null, 18)]);
    const lineNullSlots = runUnused([mineral, mkChest(2, unusedRole, { WoodHelm: 3 }, 0, null)]);
    const lineBothNull = runUnused([mineral, mkChest(2, unusedRole, { WoodHelm: 3 }, null, null)]);
    const lineMixed = runUnused([
      mineral,
      mkChest(2, unusedRole, { WoodHelm: 2 }, 10, 18),
      mkChest(3, unusedRole, { PeasantHelm: 1 }, null, null),
    ]);
    ok(lineNullFree.includes('[안 씀] 1종(3점) — recall 조회') && !lineNullFree.includes('포화')
      && lineNullSlots.includes('[안 씀] 1종(3점) — recall 조회') && !lineNullSlots.includes('포화')
      && lineBothNull.includes('[안 씀] 1종(3점) — recall 조회') && !lineBothNull.includes('포화')
      && lineMixed.includes('[안 씀] 2종(3점) — recall 조회') && !lineMixed.includes('포화'),
      'SALV-D5: null free/slots unused chests are excluded from saturation calculation (never treated as 0)',
      JSON.stringify({ lineNullFree, lineNullSlots, lineBothNull, lineMixed }));
  }
}

if (!game) {
  console.log('SBC3: SKIPPED (no KG data)');
} else {
  console.log('SBC3. select.mjs + assemble.mjs + select-retrieve.mjs structured targeted_takes + fail-recheck noway');
  const table = loadTable();
  const idOf = (n) => +game.byName.get(n).slice(2);
  const known = { seenId: ['CopperWorkbench', 'CopperBar', 'CopperMiningPick', 'Wood'].map(idOf), heldId: ['Wood'].map(idOf) };
  // 40+ area-summary mode (outside_lines empty, chests has area summary only) + structured targeted_takes
  const rep = {
    wake: { trigger: 'periodic' },
    timeline: [],
    state: {
      work: {
        goal_now: { text: 'CopperBar 5개 꺼내기', by: 'me' },
        plan: { next: ['craft CopperMiningPick 1'] },
      },
      body: { me: { hp: '100/100', hunger: 80, tile: '0,0', bag: { Wood: 5 } } },
      world: { places: ['station:CopperWorkbench@4,0 본 제작대, 4칸'], chests: ['area:80,-40,16 — 열어 본 것 1개; 상자별 내용은 그 구역에 가서 봄'], can_do: {} },
    },
    recent: {},
  };
  const gf = goalFacts({
    now: { do: 'take', item: 'CopperBar', count: 5, mode: '', slot: -1 },
    plan: [{ do: 'craft', item: 'CopperMiningPick', count: 1, count_is: 'total', mode: '', slot: -1, at: 'next' }],
  });
  const stAreaTargeted = {
    v: 2,
    scopes: { know: { label: '아는 상자 합(남의 몫 포함)', summed: 0, items: {}, unseen: [], noway: [] } },
    targeted_takes: [{ item: 'CopperBar', x: 80, y: -40 }],
    outside_lines: [],
    stations: [{ key: 'station:CopperWorkbench@4,0', kind: 'station', id: 'CopperWorkbench', x: 4, y: 0, in_view: false }],
    chests: [{ key: 'chest:InventoryChest@80,-40', id: 'InventoryChest', x: 80, y: -40, base: '', opened: true, prompt_visible: true, items: { CopperBar: 7 } }],
  };
  const R = retrieve(rep, { game, view: viewForCall(game, kg.openView(game, known), rep), table, stock: stAreaTargeted, goalFacts: gf, eventsFacts: eventsFrom(rep) });
  const factJoined = R.facts.join('\n');
  ok(factJoined.includes('지목 상자 chest:80,-40: 7개'),
    'select-retrieve.mjs annotates targeted outside chest count from structured targeted_takes + chests[].items even in 40+ area mode', factJoined);

  // Unopened targeted chest must say "안 열어 봄" and NEVER fabricate "0개"
  const stUnopenedTargeted = {
    ...stAreaTargeted,
    chests: [{ key: 'chest:InventoryChest@80,-40', id: 'InventoryChest', x: 80, y: -40, base: '', opened: false, prompt_visible: true }],
  };
  const rUnopened = retrieve(rep, { game, view: viewForCall(game, kg.openView(game, known), rep), table, stock: stUnopenedTargeted, goalFacts: gf, eventsFacts: eventsFrom(rep) });
  const factUnopened = rUnopened.facts.join('\n');
  ok(factUnopened.includes('지목 상자 chest:80,-40: 안 열어 봄') && !factUnopened.includes('chest:80,-40: 0개'),
    'select-retrieve.mjs marks unopened targeted take chest as 안 열어 봄 and never fabricates 0개', factUnopened);

  // Full select -> assemble (itemNames translation) + noway_shown.base preserved across LOD 0
  const chests = [
    { key: 'chest:InventoryChest@1,0', id: 'InventoryChest', x: 1, y: 0, base: 'base', opened: true, free: 5, slots: 18, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'groups', groups: ['mineral'], tag: '[광물]' }, items: { CopperBar: 12, Wood: 50 } },
    { key: 'chest:InventoryChest@2,0', id: 'InventoryChest', x: 2, y: 0, base: 'base', opened: true, free: 4, slots: 18, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'groups', groups: ['placeable'], tag: '[설치물]' }, items: { CopperWorkbench: 1, Furnace: 2, Torch: 10 } },
    { key: 'chest:InventoryChest@3,0', id: 'InventoryChest', x: 3, y: 0, base: 'base', opened: true, free: 9, slots: 18, opened_unix: 100, noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'unused', groups: [], tag: '[안 씀]' }, items: { WoodHelm: 2 } },
    { key: 'chest:InventoryChest@7,0', id: 'InventoryChest', x: 7, y: 0, base: 'base', opened: true, free: 3, slots: 18, opened_unix: 100, noway: true, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'groups', groups: ['material'], tag: '[재료]' }, items: { Slime: 5 } },
  ];
  const scLod0 = makeBaseScenario({ trigger: 'periodic', slim: true, standing: '', chests, noway: [{ at: [7, 0], items: { Slime: 5 } }] });
  const scLod1 = makeBaseScenario({ trigger: 'periodic', slim: true, standing: 'base', chests, noway: [{ at: [7, 0], items: { Slime: 5 } }] });
  const selector = createSelector({ game, briefRaw, cfg: {}, logsDir: null });
  const itemNames = createItemNames(game);
  const asm0 = assemble({ selector, body: scLod0.body, brief: briefRaw.split('{{name}}').join('Claude'), itemNames },
    { pk: 'w/claude', report: scLod0.report, name: 'Claude', recall: true, canRecall: true, side: readSideBundle(scLod0.body, scLod0.report) });
  const asm1 = assemble({ selector, body: scLod1.body, brief: briefRaw.split('{{name}}').join('Claude'), itemNames },
    { pk: 'w/claude', report: scLod1.report, name: 'Claude', recall: true, canRecall: true, side: readSideBundle(scLod1.body, scLod1.report) });
  ok(asm0.sel?.log?.base_chest_lod === 0 && asm0.noWayChests.includes('chest:7,0') && asm0.turn.includes('총 6종 — 상세는 recall로 조회'),
    'select + assemble LOD 0 translates cleanly and preserves noway_shown.base for fail-recheck', JSON.stringify({ lod: asm0.sel?.log?.base_chest_lod, noWay: asm0.noWayChests }));
  ok(asm1.sel?.log?.base_chest_lod === 1 && asm1.noWayChests.includes('chest:7,0')
    && asm1.turn.includes('구리 주괴 12') && asm1.turn.includes('제작대: 구리 작업대 1·용광로 2') && asm1.turn.includes('[안 씀] 1종(2점)'),
    'select + assemble LOD 1 translates item and station names into Korean display names', asm1.turn.slice(0, 1200));
}

console.log(fails ? `${fails}/${checks} CHECKS FAILED` : `ALL ${checks} SELECT-BASE-CHESTS CHECKS OK`);
process.exit(fails ? 1 : 0);
