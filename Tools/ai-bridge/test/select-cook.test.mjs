// select-cook.test.mjs — offline tests for cookedEffectsOf, cookLod, formatCook, select/assemble integration,
// legacy v5 no-op compatibility, outpost chest labels, 14-item cap + pinned second, and Korean localization.
// Run: node Tools/ai-bridge/test/select-cook.test.mjs
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { cookLod, formatCook, COOK_MAX_ITEMS } from '../select-cook.mjs';
import { createSelector, readSideBundle } from '../select.mjs';
import { assemble } from '../assemble.mjs';
import { createItemNames } from '../item-names.mjs';
import { findGame } from '../memory.mjs';
import { cookedEffectsOf } from '../../knowledge/kg.mjs';
import { goalFacts, worldFacts, eventsFrom } from './report-fixture.mjs';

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

const makeSide = ({ standing = '', now = { do: 'explore', item: '', count: 0, mode: '', slot: -1 }, plan = [], cook = { has_output: false, bag: [], chest: [], chest_base: '' }, hunger = 80 } = {}) =>
  readSideBundle({
    stock: { v: 2, standing, scopes: { know: { label: 'k', items: {}, unseen: [], noway: [] } }, outside_lines: [], stations: [], chests: [] },
    goal_facts: goalFacts({ now, plan }),
    world_facts: worldFacts({ cook, food: { hunger } }),
  });

const makeReport = ({ trigger = 'periodic', cook = { pots: '없음', ingredients: '없음' }, hostOrders = [] } = {}) => ({
  wake: { trigger, slim: true },
  timeline: [],
  state: {
    work: {
      goal_now: { text: '탐험', by: 'me' },
      ...(hostOrders.length ? { host_orders: hostOrders } : {}),
    },
    body: { me: { hp: '100/100', hunger: 80, tile: '80,80', bag: {} } },
    world: { cook, places: [], can_do: {} },
  },
  recent: {},
});

console.log('SC1. cookLod conditions (LOD 0 away vs LOD 1 triggers, cook output, low hunger, cook goal/plan, host orders)');
{
  const away = makeSide();
  ok(cookLod(makeReport({ trigger: 'periodic' }), away) === 0, 'away periodic with full hunger is LOD 0');
  ok(cookLod(makeReport({ trigger: 'rare_find' }), away) === 0, 'away rare_find with full hunger is LOD 0');
  for (const trig of ['low_hunger', 'low_hp', 'fight_end', 'host_said', 'goal_done']) {
    ok(cookLod(makeReport({ trigger: trig }), away) === 1, `trigger ${trig} is LOD 1`);
  }
  ok(cookLod(makeReport(), makeSide({ standing: 'base' })) === 1, 'standing in base is LOD 1');
  ok(cookLod(makeReport(), makeSide({ cook: { has_output: true, bag: [], chest: [], chest_base: '' } })) === 1, 'cook.hasOutput is LOD 1');
  ok(cookLod(makeReport(), makeSide({ hunger: 39 })) === 1
    && cookLod(makeReport(), makeSide({ hunger: 40 })) === 0
    && cookLod(makeReport(), makeSide({ hunger: -1 })) === 0,
    'hunger < 40 boundary (39 -> LOD 1, 40/-1 -> LOD 0)');
  ok(cookLod(makeReport(), makeSide({ now: { do: 'cook', item: 'Mushroom', count: 2, mode: 'put', slot: -1 } })) === 1, 'goal.now.do === cook is LOD 1');
  ok(cookLod(makeReport(), makeSide({ plan: [{ do: 'cook', item: 'BombPepper', second: 'GlowingTulipFlower', count: 2, count_is: '', mode: 'put', slot: -1, at: 'left' }] })) === 1,
    'plan containing cook (even at left/held) is LOD 1');
  ok(cookLod(makeReport({ hostOrders: [{ id: 1, text: '버프 음식 요리해 줘', closed: false }] }), away) === 1
    && cookLod(makeReport({ hostOrders: [{ id: 1, text: '이속 요리해 줘', closed: true }] }), away) === 0
    && cookLod(makeReport({ hostOrders: [{ id: 1, text: '구리 광석 캐 줘', closed: false }] }), away) === 0,
    'active host_orders matching cook keywords trigger LOD 1; closed/unrelated orders stay LOD 0');
}

console.log('SC2. Legacy v5 no-op, empty ingredients, best removal, LOD 0 summary, and outpost chest labels');
{
  const legacySide = readSideBundle({
    world_facts: worldFacts({ cook: { has_output: false } }),
    goal_facts: goalFacts({ now: null }),
  });
  const legacyRep = makeReport({ cook: { pots: '없음', ingredients: 'Mushroom 4', best: 'Mushroom+Mushroom' } });
  const before = JSON.stringify(legacyRep);
  const resLegacy = formatCook(legacyRep, { side: legacySide, game });
  ok(!resLegacy.applied && resLegacy.report === legacyRep && JSON.stringify(legacyRep) === before,
    'legacy v5 without bag/chest/chest_base is exact no-op');

  const emptySide = makeSide({ standing: 'base', cook: { has_output: false, bag: [], chest: [], chest_base: '' } });
  const withBest = makeReport({ cook: { pots: '없음', ingredients: 'old', best: 'old best' } });
  const resEmpty = formatCook(withBest, { side: emptySide, game });
  ok(resEmpty.applied && resEmpty.report.state.world.cook.ingredients === '없음'
    && !('best' in resEmpty.report.state.world.cook) && withBest.state.world.cook.best === 'old best',
    '0 ingredients outputs 없음, removes best, and does not mutate input report');

  const sixSide = makeSide({
    cook: {
      has_output: false,
      bag: [['HeartBerry', 4]],
      chest: [['BombPepper', 75], ['Carrock', 10], ['GlowingTulipFlower', 23], ['HeartBerryRare', 3], ['Mushroom', 56]],
      chest_base: 'base',
    },
  });
  const resLod0 = formatCook(makeReport(), { side: sixSide, game });
  ok(resLod0.applied && resLod0.lod === 0 && resLod0.shown === 0 && resLod0.more === 0
    && resLod0.report.state.world.cook.ingredients === '보유 재료 6종(가방 1·상자 5)',
    `LOD 0 summary: ${resLod0.report.state.world.cook.ingredients}`);

  const bagOnlyLod0 = formatCook(makeReport(), { side: makeSide({ cook: { has_output: false, bag: [['HeartBerry', 2], ['Mushroom', 3]], chest: [], chest_base: '' } }), game });
  const chestOnlyLod0 = formatCook(makeReport(), { side: makeSide({ cook: { has_output: false, bag: [], chest: [['Carrock', 5]], chest_base: 'tile:40,-12' } }), game });
  ok(bagOnlyLod0.report.state.world.cook.ingredients === '보유 재료 2종(가방 2)'
    && chestOnlyLod0.report.state.world.cook.ingredients === '보유 재료 1종(전초기지 tile:40,-12 상자 1)',
    'LOD 0 bag-only and outpost chest-only labels');

  const outpostLod1 = formatCook(makeReport(), {
    side: makeSide({ standing: 'tile:40,-12', cook: { has_output: false, bag: [['Mushroom', 2]], chest: [['Carrock', 10], ['Mushroom', 5]], chest_base: 'tile:40,-12' } }),
    game: null,
  });
  ok(outpostLod1.applied && outpostLod1.lod === 1
    && outpostLod1.report.state.world.cook.ingredients === 'Mushroom(가방 2·전초기지 tile:40,-12 상자 5) / Carrock(전초기지 tile:40,-12 상자 10)',
    `LOD 1 outpost label + game:null safe fallback: ${outpostLod1.report.state.world.cook.ingredients}`);
}

console.log('SC3. Synthetic cookedEffectsOf filtering (id=0, hide, requireKo, neg debuff)');
{
  const synthGame = {
    nodes: {
      'c:0': { id: 0, name: 'None', ko: '없음' },
      'c:4': { id: 4, name: 'MovementSpeed', dec: 1, ko: '이동 속도 {0}%' },
      'c:8': { id: 8, name: 'HungerAddition', ko: '음식 {0}' },
      'c:39': { id: 39, name: 'MovementSpeedNegative', dec: 1, neg: 1, ko: '이동 속도 {0}%' },
      'c:99': { id: 99, name: 'InternalOnly' },
      'c:100': { id: 100, name: 'HiddenCond', hide: 1, ko: '숨김 +{0}' },
      'o:1': {
        id: 1,
        name: 'TestIng',
        facts: {
          item: {
            cookedEffects: [
              { conditionId: 0, value: 99, durationSec: 10 },
              { conditionId: 4, value: 150, durationSec: 60 },
              { conditionId: 8, value: 12, durationSec: 0 },
              { conditionId: 39, value: -200, durationSec: 10 },
              { conditionId: 99, value: 50, durationSec: 30 },
              { conditionId: 100, value: 30, durationSec: 30 },
            ],
          },
        },
      },
    },
  };
  const eff = cookedEffectsOf(synthGame, 'o:1', { requireKo: true });
  ok(eff && eff.hunger === 12 && eff.posBuffCount === 1
    && JSON.stringify(eff.texts) === '["음식 +12","이동 속도 +15.0% (60초)","이동 속도 -20.0% (10초)"]',
    `cookedEffectsOf filters id=0/hide/no-ko, sorts hunger first, excludes neg from posBuffCount: ${JSON.stringify(eff)}`);
}

console.log('SC4. 14-item cap, pinned second/order sorting, tail source accuracy, and canRecall=false');
{
  // Build 18 synthetic ingredients with distinct hunger / buff traits
  const nodes = {
    'c:8': { id: 8, name: 'HungerAddition', ko: '음식 {0}' },
    'c:4': { id: 4, name: 'MovementSpeed', dec: 1, ko: '이동 속도 {0}%' },
    'c:39': { id: 39, name: 'Slow', dec: 1, neg: 1, ko: '이동 속도 {0}%' },
  };
  const byName = new Map();
  const mkIng = (idx, name, { hunger = 10, buff = false, debuff = false } = {}) => {
    const k = `o:${100 + idx}`;
    const cookedEffects = [{ conditionId: 8, value: hunger, durationSec: 0 }];
    if (buff) cookedEffects.push({ conditionId: 4, value: 100, durationSec: 60 });
    if (debuff) cookedEffects.push({ conditionId: 39, value: -100, durationSec: 10 });
    nodes[k] = { id: 100 + idx, name, ko: name, facts: { item: { cookedEffects } } };
    byName.set(name, k);
  };
  // Buffed ingredients (Ing01..Ing06) intentionally have LOWER hunger (10..15) and qty (1..6)
  // than unbuffed high-hunger ingredients (Ing07..Ing10: hunger 27..30, qty 7..10) to prove priority 3 (buff) > 4 (hunger) > 5 (qty).
  const chest18 = [];
  for (let i = 1; i <= 17; i++) {
    const nm = `Ing${String(i).padStart(2, '0')}`;
    const hunger = i <= 6 ? 9 + i : i <= 10 ? 20 + i : 5;
    mkIng(i, nm, { hunger, buff: i <= 6, debuff: i === 17 });
    chest18.push([nm, i]);
  }
  mkIng(18, 'PinnedSecondIng', { hunger: 1, buff: false });
  chest18.push(['PinnedSecondIng', 1]);
  const sGame = { nodes, byName, edges: [], out: {}, in: {} };

  const side18 = makeSide({
    standing: 'base',
    now: { do: 'cook', item: 'Ing15', second: 'PinnedSecondIng', count: 1, mode: 'put', slot: -1 },
    cook: { has_output: false, bag: [['Ing14', 2]], chest: chest18.filter(([id]) => id !== 'Ing14'), chest_base: 'base' },
  });
  const r18 = formatCook(makeReport(), { side: side18, game: sGame, canRecall: true });
  const ing18 = r18.report.state.world.cook.ingredients;
  const posBuff = ing18.indexOf('Ing01(상자 1):');
  const posUnbuffHigh = ing18.indexOf('Ing10(상자 10):');
  const posQtyTieHi = ing18.indexOf('Ing17(상자 17):');
  ok(COOK_MAX_ITEMS === 14 && r18.applied && r18.lod === 1 && r18.shown === 14 && r18.more === 4
    && ing18.startsWith('Ing15(상자 15):') && ing18.includes('PinnedSecondIng(상자 1):')
    && ing18.includes('Ing14(가방 2):')
    && posBuff > 0 && posUnbuffHigh > posBuff && posQtyTieHi > posUnbuffHigh
    && ing18.endsWith(' / 외 4종(상자) — 필요 시 recall game uses/find 조회'),
    `18 items capped to 14 with pinned now.item/now.second + bag + low-hunger buff > high-hunger unbuffed > qty: ${ing18}`);

  // Deferred plan_now (now=null during idle deposit): plan_now.item & plan_now.second both pinned + cookLod=1
  const sidePlanNow = makeSide({
    standing: '',
    now: { do: 'gather', item: 'Wood', count: 1, mode: '', slot: -1 },
    cook: { has_output: false, bag: [], chest: chest18, chest_base: 'base' },
  });
  sidePlanNow.goal.now = null;
  sidePlanNow.goal.plan_now = { do: 'cook', item: 'Ing15', second: 'PinnedSecondIng' };
  const rPlanNow = formatCook(makeReport({ trigger: 'periodic' }), { side: sidePlanNow, game: sGame, canRecall: false });
  ok(rPlanNow.applied && rPlanNow.lod === 1
    && rPlanNow.report.state.world.cook.ingredients.includes('Ing15(상자 15):')
    && rPlanNow.report.state.world.cook.ingredients.includes('PinnedSecondIng(상자 1):'),
    'plan_now cook step (now=null) pins both item and second and triggers LOD 1');

  // Closed latest host_order must NOT pin its mentioned ingredient (COOK-C3)
  const closedOrderReport = makeReport({
    hostOrders: [{ id: 9, text: 'PinnedSecondIng 요리해줘', state: '끝남', closed: true }],
  });
  const sideClosedOrder = makeSide({
    standing: 'base',
    now: { do: 'gather', item: 'Wood', count: 1, mode: '', slot: -1 },
    cook: { has_output: false, bag: [], chest: chest18, chest_base: 'base' },
  });
  const rClosedOrder = formatCook(closedOrderReport, { side: sideClosedOrder, game: sGame, canRecall: false });
  ok(!rClosedOrder.report.state.world.cook.ingredients.includes('PinnedSecondIng('),
    'closed latest host order does not pin its mentioned ingredient');

  const r18NoRecall = formatCook(makeReport(), { side: side18, game: sGame, canRecall: false });
  ok(r18NoRecall.report.state.world.cook.ingredients.endsWith(' / 외 4종(상자)')
    && !r18NoRecall.report.state.world.cook.ingredients.includes('recall'),
    'canRecall=false omits recall hint');

  // All dropped items bag-only -> tail says (가방)
  const bag16 = Array.from({ length: 16 }, (_, i) => [`Ing${String(i + 1).padStart(2, '0')}`, 2]);
  const rBagTail = formatCook(makeReport(), {
    side: makeSide({ standing: 'base', cook: { has_output: false, bag: bag16, chest: [], chest_base: '' } }),
    game: sGame,
    canRecall: false,
  });
  ok(rBagTail.report.state.world.cook.ingredients.endsWith(' / 외 2종(가방)'),
    `all bag-only dropped items show (가방): ${rBagTail.report.state.world.cook.ingredients}`);

  // Mixed bag + chest dropped items -> omits source parens
  const bagMix = Array.from({ length: 15 }, (_, i) => [`Ing${String(i + 1).padStart(2, '0')}`, 2]);
  const rMixTail = formatCook(makeReport(), {
    side: makeSide({ standing: 'base', cook: { has_output: false, bag: bagMix, chest: [['Ing16', 1]], chest_base: 'base' } }),
    game: sGame,
    canRecall: false,
  });
  ok(rMixTail.report.state.world.cook.ingredients.endsWith(' / 외 2종'),
    `mixed dropped sources omit misleading source parens: ${rMixTail.report.state.world.cook.ingredients}`);
}

if (game) {
  console.log('SC5. Real KG cookedEffectsOf + createSelector + assemble + itemNames Korean E2E');
  const bpEff = cookedEffectsOf(game, game.byName.get('BombPepper'), { requireKo: true });
  const afEff = cookedEffectsOf(game, game.byName.get('AFDrink4'), { requireKo: true });
  const ccEff = cookedEffectsOf(game, game.byName.get('ChewyConeCandy'), { requireKo: true });
  ok(bpEff && bpEff.hunger === 10 && bpEff.posBuffCount === 1 && bpEff.texts[0] === '음식 +10' && bpEff.texts[1] === '이동 속도 +21.0% (60초)',
    `real BombPepper cookedEffects: ${JSON.stringify(bpEff)}`);
  ok(afEff && afEff.posBuffCount === 0 && ccEff && ccEff.posBuffCount === 1,
    `real negative debuffs (AFDrink4 posBuffCount=${afEff?.posBuffCount}, ChewyConeCandy posBuffCount=${ccEff?.posBuffCount})`);

  const itemNames = createItemNames(game);
  const selector = createSelector({ game, briefRaw, cfg: {}, logsDir: null });
  const whole = briefRaw.split('{{name}}').join('Claude');
  const repBase = {
    wake: { trigger: 'periodic', slim: true },
    timeline: [],
    state: {
      work: { goal_now: { text: '탐험', by: 'me' } },
      body: { me: { hp: '100/100', hunger: 80, tile: '0,0', bag: { HeartBerry: 4 } } },
      world: { cook: { pots: '없음', ingredients: 'HeartBerry 4' }, places: [], can_do: {} },
    },
    recent: {},
  };
  const sixCook = {
    has_output: false,
    bag: [['HeartBerry', 4]],
    chest: [['BombPepper', 75], ['Carrock', 10], ['GlowingTulipFlower', 23], ['HeartBerryRare', 3], ['Mushroom', 56]],
    chest_base: 'base',
  };
  const wf = worldFacts({ cook: sixCook, food: { hunger: 80 } });
  const gf = goalFacts({ now: { do: 'explore', item: '', count: 0, mode: '', slot: -1 }, plan: [] });
  const ef = eventsFrom(repBase);
  const stInBase = { v: 2, standing: 'base', scopes: { know: { label: 'k', items: {}, unseen: [], noway: [] } }, outside_lines: [], stations: [], chests: [] };
  const stAway = { ...stInBase, standing: '' };

  const asmLod1 = assemble(
    { selector, itemNames, body: { report_id: 1, goal_rev: 1, report: repBase }, brief: whole },
    { pk: 'w/claude', report: repBase, name: 'Claude', stock: stInBase, goalFacts: gf, eventsFacts: ef, worldFacts: wf },
  );
  const sentLod1 = JSON.parse(asmLod1.turn.split('이번 구간 보고(JSON):\n')[1].split('\n')[0]);
  const ingKo = sentLod1.state.world.cook.ingredients;
  ok(asmLod1.sel?.log?.cook_lod === 1 && asmLod1.sel?.log?.cook_shown === 6 && asmLod1.sel?.log?.cook_more === 0
    && !('best' in sentLod1.state.world.cook)
    && ingKo.includes('원기 베리(가방 4): 음식 +19')
    && ingKo.includes('폭탄 후추(상자 75): 음식 +10, 이동 속도 +21.0% (60초)')
    && ingKo.includes('불빛 튤립(상자 23): 음식 +2, 파랑 불빛 +5 (600초)')
    && ingKo.includes('금색 원기 베리(상자 3): 음식 +18'),
    `real E2E LOD 1 Korean cook.ingredients: ${ingKo}`);

  const asmLod0 = assemble(
    { selector, itemNames, body: { report_id: 2, goal_rev: 1, report: repBase }, brief: whole },
    { pk: 'w/claude', report: repBase, name: 'Claude', stock: stAway, goalFacts: gf, eventsFacts: ef, worldFacts: wf },
  );
  const sentLod0 = JSON.parse(asmLod0.turn.split('이번 구간 보고(JSON):\n')[1].split('\n')[0]);
  ok(asmLod0.sel?.log?.cook_lod === 0 && asmLod0.sel?.log?.cook_shown === 0
    && sentLod0.state.world.cook.ingredients === '보유 재료 6종(가방 1·상자 5)',
    `real E2E LOD 0 cook.ingredients: ${sentLod0.state.world.cook.ingredients}`);

  // Switch independence: selectCut=false, selectFacts=false, selectBrief=true still formats cook
  const selMin = createSelector({ game, briefRaw, cfg: { selectCut: false, selectFacts: false, selectBrief: true }, logsDir: null });
  const rMin = selMin.select({ pk: 'w/claude', report: repBase, name: 'Claude', stock: stInBase, goalFacts: gf, eventsFacts: ef, worldFacts: wf });
  ok(rMin.log.cook_lod === 1 && rMin.report.state.world.cook.ingredients.includes('BombPepper(상자 75): 음식 +10, 이동 속도 +21.0% (60초)'),
    'selectCut=false & selectFacts=false still formats cook when select() is active');
} else {
  console.log('  [SKIP] real KG checks (no KG_DATA)');
}

console.log(fails === 0 ? `SELECT-COOK CHECKS OK (${checks})` : `SELECT-COOK FAILED (${fails}/${checks})`);
process.exit(fails === 0 ? 0 : 1);
