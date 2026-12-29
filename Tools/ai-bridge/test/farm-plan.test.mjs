// farm-plan.test.mjs — unit and integration checks for deep farm planning:
// 1. farm-cook.mjs: 3-item cooking formula ([dish, primary, secondary]), golden pair, perm HP, openWorldView boundary,
//    chest cooked grouping, chest item classification (including Bomb & potions), cooking buff reverse search.
// 2. item-names.mjs & farm-cook.mjs: GOAL_GROUND_KO bidirectional mapping (no Sand/Sea collision),
//    graph.json facts.tile.tile.tileset.name allowed grounds & 15 seeds reverse mapping.
// 3. farm-judge.mjs: qGame reuse, selected-way preflight, retry_note Korean translation, multi-turn fake LLM
//    (0-round, 2-tool round, repeat guard, deadline + rWrap wrap turn, farm-work temp dir cleanup, noSeed:true).
// 4. strategy-store.mjs, strategy.mjs & hub.mjs: absence of facilities.farm on member strategy, [중추 방침] 1-line display,
//    standalone hub_request (atomic hub_out -> drain -> hub inbox), hub farm_request commit (farm_out) -> hubReply -> farmApplied ACK.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { test } from 'node:test';
import { DEFAULT_KG, loadGame } from '../memstore.mjs';
import { createItemNames, groundKo, groundId } from '../item-names.mjs';
import {
  buildOpenWorldView,
  classifyChestItems,
  findCookIngredientsByBuff,
  groupChestCooked,
  seedFactOf,
  seedFacts,
  simulateCook,
} from '../farm-cook.mjs';
import {
  buildFarmFirstTurn,
  checkFarmPlanConfig,
  loadFarmBrief,
  localizeBedMapText,
  localizeRetryNote,
  mapFarmAnswerToEnglish,
  resolveFarmPlanEntry,
  runFarmJudge,
  runFarmToolCall,
} from '../farm-judge.mjs';
import { createJudge, oneObject } from '../judge.mjs';
import { roundEven } from '../memderive.mjs';
import { createStrategy, extractSnapshot, formatStateDelta, freezeStrategyInput, parseStrategyJson } from '../strategy.mjs';
import { createStrategyStore, normalizeHubOut } from '../strategy-store.mjs';
import { createHub } from '../hub.mjs';
import { makeTable } from '../llm/table.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const FALLBACK_KG = path.resolve(HERE, '..', '..', '..', '..', 'CoreKeeperModSDK', 'Tools', 'knowledge', 'data');
const KG_DIR = process.env.KG_DATA
  || (fs.existsSync(path.join(DEFAULT_KG, 'current.txt')) ? DEFAULT_KG : FALLBACK_KG);
const game = fs.existsSync(path.join(KG_DIR, 'current.txt')) ? loadGame(KG_DIR) : null;
assert.ok(game, `KG_DATA graph.json required (tried ${KG_DIR})`);
const itemNames = createItemNames(game);
const idOf = (name) => Number(game.byName.get(name).slice(2));

const W = 'd'.repeat(32);

test('1. farm-cook: 3-item cooking formula, rarity/golden multipliers, perm HP, closed boundary', () => {
  // GlowingTulipFlower x2 -> CookedSalad hunger 5 (dish=5 overrides raw cookedEffects hunger=2)
  const tulip2 = simulateCook(game, 'GlowingTulipFlower', 'GlowingTulipFlower');
  assert.equal(tulip2.ok, true);
  assert.equal(tulip2.dishId, 'CookedSalad');
  assert.equal(tulip2.hunger, 5);
  assert.equal(tulip2.mult, 1);

  // Normal / Rare (1.25) / Epic (1.5)
  const hbNorm = simulateCook(game, 'HeartBerry', 'BombPepper');
  const hbRare = simulateCook(game, 'HeartBerry', 'BombPepper', { rarity: 'rare' });
  const hbEpic = simulateCook(game, 'HeartBerry', 'BombPepper', { rarity: 'epic' });
  assert.equal(hbNorm.ok, true);
  assert.equal(hbNorm.dishId, 'CookedPudding');
  assert.equal(hbRare.dishId, 'CookedPuddingRare');
  assert.equal(hbRare.mult, 1.25);
  assert.equal(hbRare.hunger, roundEven(19 * 1.25));
  assert.equal(hbEpic.dishId, 'CookedPuddingEpic');
  assert.equal(hbEpic.mult, 1.5);
  assert.equal(hbEpic.hunger, 28); // Unity math.round (round-to-even): 19 * 1.5 = 28.5 -> 28

  // Golden primary priority: HeartBerry + CarrockRare -> primary becomes CarrockRare (CookedDipSnackRare)
  const goldenSecond = simulateCook(game, 'HeartBerry', 'CarrockRare');
  assert.equal(goldenSecond.ok, true);
  assert.equal(goldenSecond.primaryId, 'CarrockRare');
  assert.equal(goldenSecond.secondaryId, 'HeartBerry');
  assert.equal(goldenSecond.dishId, 'CookedDipSnackRare');
  assert.equal(goldenSecond.mult, 1.25);

  // Golden pair: HeartBerryRare (hunger 18) + CarrockRare (hunger 13) -> 1.25 * 1.15
  const goldenPair = simulateCook(game, 'HeartBerryRare', 'CarrockRare');
  assert.equal(goldenPair.ok, true);
  assert.equal(goldenPair.goldenPair, true);
  assert.ok(Math.abs(goldenPair.mult - 1.25 * 1.15) < 1e-9);
  assert.equal(goldenPair.hunger, roundEven(18 * 1.25 * 1.15));

  // Permanent max health (GiantMushroom + AmberLarva): summed WITHOUT rarity multiplier
  const permPair = simulateCook(game, 'GiantMushroom', 'AmberLarva', { rarity: 'epic' });
  assert.equal(permPair.ok, true);
  const gmPerm = game.nodes[game.byName.get('GiantMushroom')].facts.item.cookedEffects
    .find((e) => e.condition?.name === 'IncreasedMaxHealthPermanent').value;
  const alPerm = game.nodes[game.byName.get('AmberLarva')].facts.item.cookedEffects
    .find((e) => e.condition?.name === 'IncreasedMaxHealthPermanent').value;
  const resPerm = permPair.effects.find((e) => e.name === 'IncreasedMaxHealthPermanent');
  assert.equal(resPerm.value, gmPerm + alPerm);

  // Closed ingredient rejected by openWorldView
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'farm-cook-'));
  try {
    const cDir = path.join(tmp, W, 'claude');
    const gDir = path.join(tmp, W, 'gpt');
    fs.mkdirSync(cDir, { recursive: true });
    fs.mkdirSync(gDir, { recursive: true });
    fs.writeFileSync(path.join(cDir, 'known.json'), JSON.stringify({ seenId: [idOf('HeartBerry')], heldId: [idOf('HeartBerry')] }));
    fs.writeFileSync(path.join(gDir, 'known.json'), JSON.stringify({ seenId: [idOf('BombPepper')], heldId: [] }));
    const openView = buildOpenWorldView(game, {
      aiPlayers: tmp,
      world: W,
      members: ['claude'], // always unions all 4 members regardless of online subset
      liveStations: ['CookingPot', 'AlchemyTable'],
      ownedSeeds: [{ seed: 'CarrockSeed', crop: 'Carrock', bag: 2, chest: 0, planted: 0 }],
    });

    // Union of all 4 members (claude + offline gpt) opens HeartBerry & BombPepper; ownedSeeds opens CarrockSeed/Carrock
    assert.equal(simulateCook(game, 'HeartBerry', 'BombPepper', { view: openView }).ok, true);
    assert.equal(simulateCook(game, 'HeartBerry', 'Carrock', { view: openView }).ok, true);
    assert.ok(seedFactOf(game, 'CarrockSeed', openView));
    assert.equal(seedFactOf(game, 'SunriceSeed', openView), null);
    const closedSim = simulateCook(game, 'HeartBerry', 'Sunrice', { view: openView });
    assert.equal(closedSim.ok, false);
    assert.equal(closedSim.error, 'closed');
    assert.ok(closedSim.detail.includes(itemNames.displayOf('Sunrice')) && !closedSim.detail.includes('Sunrice'));

    // groupChestCooked groups identical buff combos
    const grouped = groupChestCooked(game, [
      { food: 'CookedPudding', primary: 'HeartBerry', secondary: 'BombPepper', rarity: 1, golden_pair: false, count: 4 },
      { food: 'CookedWrap', primary: 'BombPepper', secondary: 'HeartBerry', rarity: 1, golden_pair: false, count: 3 },
      { food: 'CookedPanCurry', primary: 'Sunrice', secondary: 'HeartBerry', rarity: 1, golden_pair: false, count: 5 }, // Sunrice closed -> excluded
    ], openView);
    assert.equal(grouped.totalCount, 7);
    assert.equal(grouped.groups.length, 1);
    assert.equal(grouped.groups[0].count, 7);

    // classifyChestItems includes Bomb & HealingPotion & LarvaMeat via open AlchemyTable, excludes closed Sunrice & OrangeCaveGuppy
    const classified = classifyChestItems(game, {
      HeartBerry: 12,
      HealingPotion: 5,
      Bomb: 8,
      Sunrice: 99, // closed
      LarvaMeat: 4, // opened via AlchemyTable recipe ingredient
      OrangeCaveGuppy: 7, // closed
    }, openView);
    assert.deepEqual(classified.crops.map((x) => [x.id, x.count]), [['HeartBerry', 12]]);
    assert.deepEqual(classified.potions.map((x) => [x.id, x.count]), [['HealingPotion', 5]]);
    assert.deepEqual(classified.craftedConsumables.map((x) => [x.id, x.count]), [['Bomb', 8]]);
    assert.deepEqual(classified.nonCropCookIngredients.map((x) => [x.id, x.count]), [['LarvaMeat', 4]]);

    // findCookIngredientsByBuff finds open BombPepper for '이동 속도' and excludes closed items
    const speedHits = findCookIngredientsByBuff(game, '이동 속도', openView);
    assert.ok(speedHits.hits >= 1);
    assert.ok(speedHits.items.some((it) => it.id === 'BombPepper'));
    assert.ok(!speedHits.items.some((it) => it.id === 'Sunrice'));
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});

test('2. item-names & farm-cook: GOAL_GROUND_KO bidirectional mapping + 15 seeds tileset grounds', () => {
  // Bidirectional ground mapping without Sand/Sea collision
  const pairs = [
    ['Dirt', '진흙 바닥'],
    ['Turf', '이끼 바닥'],
    ['Nature', '풀 바닥'],
    ['Sea', '해변 모래 바닥'],
    ['Desert', '사막 모래 바닥'],
    ['Lava', '용암 돌 바닥'],
    ['Sand', '모래 바닥'],
    ['Stone', '돌 바닥'],
    ['Mold', '곰팡이 바닥'],
    ['Clay', '점토 바닥'],
    ['Crystal', '크리스털 바닥'],
    ['Meadow', '초원 바닥'],
    ['Oasis', '오아시스 바닥'],
  ];
  for (const [ts, ko] of pairs) {
    assert.equal(groundKo(ts), ko);
    assert.equal(itemNames.groundKo(ts), ko);
    assert.equal(groundId(ko), ts);
    assert.equal(itemNames.groundId(ko), ts);
    assert.equal(groundId(ts), ts);
    assert.equal(groundId(ts.toLowerCase()), ts);
  }
  assert.equal(groundId('모래'), 'Sand');
  assert.notEqual(groundId('모래'), 'Sea');
  assert.equal(groundId('해변 모래'), 'Sea');
  assert.equal(groundId('없는바닥'), null);

  // All 15 seeds from graph.json (600s grow time, facts.tile.tile.tileset.name derived grounds, Korean <-> ObjectID)
  const allSeeds = seedFacts(game, null);
  assert.equal(allSeeds.length, 15);
  assert.ok(allSeeds.every((s) => s.growSec === 600));
  const byId = new Map(allSeeds.map((s) => [s.seedId, s]));
  assert.deepEqual(byId.get('HeartBerrySeed').grounds, ['Dirt', 'Turf', 'Clay', 'Nature', 'Meadow', 'Oasis']);
  assert.deepEqual(byId.get('CarrockSeed').grounds, ['Stone']);
  assert.deepEqual(byId.get('PuffungiSeed').grounds, ['Mold']);
  assert.deepEqual(byId.get('PewpayaSeed').grounds, ['Sea']);
  assert.deepEqual(byId.get('SunriceSeed').grounds, ['Crystal']);
  assert.deepEqual(allSeeds.filter((s) => s.rootSpreads).map((s) => s.seedId).sort(), ['CoralRootSeed', 'GleamRootSeed', 'RootSeed']);

  for (const s of allSeeds) {
    const ko = itemNames.displayOf(s.seedId);
    const mapped = mapFarmAnswerToEnglish({
      crops: [{ seed: ko, tiles: 10 }],
      keep_seeds: [],
      why: 'ok',
    }, { game, itemNames });
    assert.equal(mapped.ok, true, `failed to reverse-map ${ko} (${s.seedId})`);
    assert.equal(mapped.mapped.crops[0].seed, s.seedId);
  }
  // Crop Korean name convenience mapping -> seed ObjectID
  const cropMapped = mapFarmAnswerToEnglish({
    crops: [{ seed: '원기 베리', tiles: 10 }],
    beds: [{ seed: '돌당근 씨앗', ground: '돌 바닥', rects: [[0, 0, 2, 2]] }],
    keep_seeds: ['심술호박 씨앗'],
    expand: { need_tiles: 30, prefer_grounds: ['해변 모래 바닥', '돌 바닥'], why: '확장' },
    why: '테스트',
  }, { game, itemNames });
  assert.equal(cropMapped.ok, true);
  assert.equal(cropMapped.mapped.crops[0].seed, 'HeartBerrySeed');
  assert.equal(cropMapped.mapped.beds[0].seed, 'CarrockSeed');
  assert.equal(cropMapped.mapped.beds[0].ground, 'Stone');
  assert.deepEqual(cropMapped.mapped.expand.prefer_grounds, ['Sea', 'Stone']);
});

test('3. farm-judge: qGame reuse, preflight, retry_note Korean, 0-round/2-tool/repeat/deadline/rWrap/cleanup', async () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'farm-judge-'));
  try {
    const aiDir = path.join(tmp, 'AIPlayers');
    const cDir = path.join(aiDir, W, 'claude');
    fs.mkdirSync(cDir, { recursive: true });
    fs.writeFileSync(path.join(cDir, 'known.json'), JSON.stringify({
      seenId: [idOf('HeartBerrySeed'), idOf('HeartBerry'), idOf('BombPepperSeed'), idOf('BombPepper'), idOf('CarrockSeed'), idOf('Carrock'), idOf('AlchemyTable'), idOf('CookingPot')],
      heldId: [idOf('HeartBerrySeed'), idOf('BombPepperSeed'), idOf('CarrockSeed')],
    }));
    const openView = buildOpenWorldView(game, { aiPlayers: aiDir, world: W, liveStations: ['CookingPot', 'AlchemyTable'] });

    // qGame reused via runFarmToolCall: station + find (with cooking buff reverse search)
    const stRes = runFarmToolCall({ tool: 'game', op: 'station', target: '연금술 작업대' }, { game, openView, itemNames });
    assert.equal(stRes.ok, true);
    assert.ok(stRes.text.includes('치유 물약'));
    const findRes = runFarmToolCall({ tool: 'game', op: 'find', target: '이동 속도' }, { game, openView, itemNames });
    assert.equal(findRes.ok, true);
    assert.ok(findRes.text.includes('폭탄 후추'));
    const badTool = runFarmToolCall({ tool: 'check_plan' }, { game, openView, itemNames });
    assert.equal(badTool.ok, false);

    // retry_note & bed_map_text Korean localization
    const retryKo = localizeRetryNote('[큰 뿌리 번식 씨앗 포함 1회 확인] RootSeed 4칸, Stone 바닥', itemNames);
    assert.ok(retryKo.includes('뿌리 씨앗') && !retryKo.includes('RootSeed') && retryKo.includes('돌 바닥'));
    const mapKo = localizeBedMapText('[밭 구역] x=0..2, y=0..1\n범례: d Dirt · s Stone(괭이 불가) · 대문자 = 일군 빈 칸\n지도 밖 밭 구역: Sea 5칸\n못 바꿈(물 옆·삽 불가): (0,0)');
    assert.ok(mapKo.includes('d 진흙 바닥') && mapKo.includes('s 돌 바닥(괭이 불가)') && mapKo.includes('해변 모래 바닥 5칸'));

    const snap = {
      v: 1,
      trigger: 'F9 deep',
      members: ['claude'],
      member_count: 1,
      prefs: ['원기 베리 10칸 이상'],
      deep_requests: [{ member: 'claude', at: 1000, why: '보스전 대비' }],
      expand_status: 'none',
      expand_why: '',
      farm_room: 20,
      dig_on: true,
      ground_on: true,
      max_fixes: 40,
      stations: ['CookingPot', 'AlchemyTable'],
      seeds: [
        { seed: 'HeartBerrySeed', crop: 'HeartBerry', bag: 4, chest: 10, planted: 6, grounds: ['Dirt', 'Turf'] },
        { seed: 'BombPepperSeed', crop: 'BombPepper', bag: 2, chest: 6, planted: 0, grounds: ['Dirt'] },
      ],
      chest_items: { HeartBerry: 10, HealingPotion: 3, Bomb: 5 },
      cooked: [{ food: 'CookedPudding', primary: 'HeartBerry', secondary: 'BombPepper', rarity: 1, golden_pair: false, count: 4 }],
      unloaded_chests: 1,
      blocks: { Dirt: { chest: 20, bag: 0, host: 0 } },
      region_grounds: ['Dirt', 'Stone'],
      bed_map_text: '[밭 구역] x=0..3, y=0..2\n범례: d Dirt\n       0123\n     2 dddd',
      prev_warnings: ['CarrockSeed: 블록 부족'],
    };

    const firstTurn = buildFarmFirstTurn({ snap, retryNote: 'RootSeed 4칸 확인', world: W, game, itemNames, aiPlayers: aiDir, openView });
    assert.ok(firstTurn.includes('뿌리 씨앗') && firstTurn.includes('미로드 상자 1개') && firstTurn.includes('폭탄 ×5') && firstTurn.includes('진흙 바닥'));

    const tbl = makeTable({});
    const entryDef = resolveFarmPlanEntry('claude', {}, tbl);
    assert.equal(entryDef.effort, 'medium');
    assert.equal(entryDef.timeoutSec, 240);
    assert.throws(() => checkFarmPlanConfig({ farmPlan: { way: 'bad-way' } }, tbl));

    // Selected-way preflight failure -> HTTP 503
    let recheckedWay = null;
    const preFail = await runFarmJudge({
      body: { world: W, kind: 'farm_plan', farm_snapshot: snap },
      member: 'claude',
      cfg: { farmPlan: { way: 'gemini-api', model: 'gemini-4-neon', effort: 'medium' }, aiPlayers: aiDir },
      table: tbl,
      llm: { wayStatus: (w) => ({ way: w, ready: false, error: 'login', detail: 'no key' }) },
      preflight: { recheckWay: async (w) => { recheckedWay = w; return { way: w, ready: false, error: 'login', detail: 'no key' }; } },
      game, itemNames, home: tmp, aiPlayers: aiDir, oneObjectFn: oneObject,
    });
    assert.equal(recheckedWay, 'gemini-api');
    assert.equal(preFail.preflightError?.status, 503);
    assert.equal(preFail.preflightError?.out?.error, 'login');

    // (a) 0-round immediate finalization + noSeed:true + farm-work & claude-config/projects cleanup
    let capturedOpenOpts = null;
    let fakeClaudeProjDir = '';
    const r0 = await runFarmJudge({
      body: { world: W, kind: 'farm_plan', farm_snapshot: snap },
      member: 'claude', cfg: { aiPlayers: aiDir }, table: tbl, game, itemNames, home: tmp, aiPlayers: aiDir, oneObjectFn: oneObject,
      openSession: (opts) => {
        capturedOpenOpts = opts;
        assert.ok(fs.existsSync(opts.dir), 'temp farm-work dir created');
        const wid = path.basename(opts.dir);
        fakeClaudeProjDir = path.join(tmp, 'claude-config', 'projects', `C--tmp-farm-work-${wid}`);
        fs.mkdirSync(fakeClaudeProjDir, { recursive: true });
        return {
          async say() {
            return {
              ok: true,
              text: JSON.stringify({
                crops: [{ seed: '원기 베리 씨앗', tiles: 12 }],
                beds: [{ seed: '원기 베리 씨앗', ground: '진흙 바닥', rects: [[0, 0, 3, 2]] }],
                keep_seeds: ['폭탄 후추 씨앗'],
                why: '즉시 확정',
              }),
              usage: { input: 100, output: 50 },
            };
          },
        };
      },
    });
    assert.equal(r0.ok, true);
    assert.equal(r0.rounds, 1);
    assert.equal(r0.toolCalls, 0);
    assert.equal(capturedOpenOpts.noSeed, true);
    assert.equal(r0.answer.crops[0].seed, 'HeartBerrySeed');
    assert.equal(r0.answer.beds[0].ground, 'Dirt');
    assert.equal(r0.answer.keep_seeds[0], 'BombPepperSeed');
    assert.equal(fs.existsSync(capturedOpenOpts.dir), false, 'farm-work dir cleaned up');
    assert.equal(fs.existsSync(fakeClaudeProjDir), false, 'claude-config/projects/*-farm-work-* cleaned up');

    // (b) 2-tool calls (game + cook_sim) then finalize
    let turnIdx2 = 0;
    const seenTurns2 = [];
    const r2 = await runFarmJudge({
      body: { world: W, kind: 'farm_plan', farm_snapshot: snap },
      member: 'claude', cfg: { aiPlayers: aiDir }, table: tbl, game, itemNames, home: tmp, aiPlayers: aiDir, oneObjectFn: oneObject,
      openSession: () => ({
        async say(turn) {
          seenTurns2.push(turn);
          turnIdx2++;
          if (turnIdx2 === 1) {
            return {
              ok: true,
              text: JSON.stringify({
                tool_calls: [
                  { tool: 'game', op: 'station', target: '연금술 작업대' },
                  { tool: 'cook_sim', pairs: [['원기 베리', '폭탄 후추']] },
                ],
              }),
              usage: { input: 100, output: 30 },
            };
          }
          return {
            ok: true,
            text: JSON.stringify({
              crops: [{ seed: '원기 베리 씨앗', tiles: 10 }, { seed: '폭탄 후추 씨앗', tiles: 6 }],
              keep_seeds: [],
              why: '도구 조회 후 확정',
            }),
            usage: { input: 150, output: 40 },
          };
        },
      }),
    });
    assert.equal(r2.ok, true);
    assert.equal(r2.rounds, 2);
    assert.equal(r2.toolCalls, 2);
    assert.ok(seenTurns2[1].includes('치유 물약') && seenTurns2[1].includes('푸딩'));
    assert.equal(r2.usage.input, 250);

    // (c) Repeat guard triggers notice and wrap after STOP_AFTER
    let repIdx = 0;
    const repTurns = [];
    const rRep = await runFarmJudge({
      body: { world: W, kind: 'farm_plan', farm_snapshot: snap },
      member: 'claude', cfg: { aiPlayers: aiDir }, table: tbl, game, itemNames, home: tmp, aiPlayers: aiDir, oneObjectFn: oneObject,
      openSession: () => ({
        async say(turn) {
          repTurns.push(turn);
          repIdx++;
          if (repIdx <= 3) {
            return { ok: true, text: JSON.stringify({ tool_calls: [{ tool: 'game', op: 'station', target: '연금술 작업대' }] }) };
          }
          return { ok: true, text: JSON.stringify({ crops: [{ seed: '원기 베리 씨앗', tiles: 10 }], keep_seeds: [], why: '반복 종료 후 확정' }) };
        },
      }),
    });
    assert.equal(rRep.ok, true);
    assert.equal(rRep.toolCalls, 1);
    assert.ok(repTurns[2].includes('반복'));
    assert.ok(repTurns[3].includes('[조회 반복 종료]'));

    // (d) Absolute deadline + rWrap wrap-up turn when remaining <= wrapReserveMs
    let fakeClock = 1_000_000;
    const wrapTurns = [];
    const wrapTimeouts = [];
    const rWrapRes = await runFarmJudge({
      body: { world: W, kind: 'farm_plan', farm_snapshot: snap, timeout_sec: 60 },
      member: 'claude', cfg: { aiPlayers: aiDir }, table: tbl, game, itemNames, home: tmp, aiPlayers: aiDir, oneObjectFn: oneObject,
      recvAt: fakeClock,
      wrapReserveMs: 20_000,
      now: () => fakeClock,
      openSession: () => ({
        async say(turn, { timeoutMs }) {
          wrapTurns.push(turn);
          wrapTimeouts.push(timeoutMs);
          if (wrapTurns.length === 1) {
            // Advance clock so only 15s left (< 20s wrapReserveMs)
            fakeClock += 45_000;
            return { ok: true, text: JSON.stringify({ tool_calls: [{ tool: 'cook_sim', pairs: [['원기 베리', '폭탄 후추']] }] }) };
          }
          return { ok: true, text: JSON.stringify({ crops: [{ seed: '원기 베리 씨앗', tiles: 10 }], keep_seeds: [], why: '마감 턴 확정' }) };
        },
      }),
    });
    assert.equal(rWrapRes.ok, true);
    assert.equal(rWrapRes.toolCalls, 0, 'skipped tool call when inside wrapReserveMs');
    assert.equal(wrapTimeouts[0], 40_000);
    assert.equal(wrapTimeouts[1], 15_000);
    assert.ok(wrapTurns[1].includes('[마감 안내]'));

    // (d2) Search turn actually hits timeout after >=1 prior lookup -> opens rWrap with remaining reserve time
    let fakeClock2 = 2_000_000;
    const timeoutTurns = [];
    const timeoutLimits = [];
    const rTimeoutWrap = await runFarmJudge({
      body: { world: W, kind: 'farm_plan', farm_snapshot: snap, timeout_sec: 60 },
      member: 'claude', cfg: { aiPlayers: aiDir }, table: tbl, game, itemNames, home: tmp, aiPlayers: aiDir, oneObjectFn: oneObject,
      recvAt: fakeClock2,
      wrapReserveMs: 20_000,
      now: () => fakeClock2,
      openSession: () => ({
        async say(turn, { timeoutMs }) {
          timeoutTurns.push(turn);
          timeoutLimits.push(timeoutMs);
          if (timeoutTurns.length === 1) {
            fakeClock2 += 5_000;
            return { ok: true, text: JSON.stringify({ tool_calls: [{ tool: 'cook_sim', pairs: [['원기 베리', '폭탄 후추']] }] }), usage: { input: 80, output: 20, reasoning: 15 } };
          }
          if (timeoutTurns.length === 2) {
            fakeClock2 += timeoutMs; // consumes search budget (35s), leaving 20s reserve >= 10s
            return { ok: false, error: 'timeout', detail: 'timeout after 35s', text: '', usage: { input: 100, output: 0, reasoning: 27 } };
          }
          return { ok: true, text: JSON.stringify({ crops: [{ seed: '원기 베리 씨앗', tiles: 10 }], keep_seeds: [], why: '검색 타임아웃 후 마감 턴 확정' }), usage: { input: 120, output: 30 } };
        },
      }),
    });
    assert.equal(rTimeoutWrap.ok, true);
    assert.equal(rTimeoutWrap.rounds, 3);
    assert.equal(rTimeoutWrap.toolCalls, 1);
    assert.deepEqual(rTimeoutWrap.toolCallNames, ['cook_sim']);
    assert.equal(timeoutLimits[1], 35_000);
    assert.equal(timeoutLimits[2], 20_000);
    assert.ok(timeoutTurns[2].includes('[도구 결과]') && timeoutTurns[2].includes('[마감 안내]'));
    assert.equal(rTimeoutWrap.usage.reasoning, 42);

    // (e) Aborted callback stops multi-turn loop immediately without extra calls or tools
    let abortedFlag = false;
    let abortedSayCount = 0;
    const rAborted = await runFarmJudge({
      body: { world: W, kind: 'farm_plan', farm_snapshot: snap },
      member: 'claude', cfg: { aiPlayers: aiDir }, table: tbl, game, itemNames, home: tmp, aiPlayers: aiDir, oneObjectFn: oneObject,
      aborted: () => abortedFlag,
      openSession: () => ({
        async say() {
          abortedSayCount++;
          abortedFlag = true;
          return { ok: true, text: JSON.stringify({ tool_calls: [{ tool: 'cook_sim', pairs: [['원기 베리', '폭탄 후추']] }] }) };
        },
      }),
    });
    assert.equal(rAborted.ok, false);
    assert.equal(rAborted.error, 'aborted');
    assert.equal(abortedSayCount, 1);
    assert.equal(rAborted.toolCalls, 0);

    // (f) Mapping failure returns raw: '' & expand bad types rejected
    const badExpand = mapFarmAnswerToEnglish({
      crops: [{ seed: '원기 베리 씨앗', tiles: 10 }],
      expand: { need_tiles: 30, prefer_grounds: '돌 바닥', why: 123 },
      why: 'ok',
    }, { game, itemNames, snap });
    assert.equal(badExpand.ok, false);
    assert.ok(badExpand.errors.some((e) => e.includes('prefer_grounds')) && badExpand.errors.some((e) => e.includes('expand.why')));

    const rMapFail = await runFarmJudge({
      body: { world: W, kind: 'farm_plan', farm_snapshot: snap },
      member: 'claude', cfg: { aiPlayers: aiDir }, table: tbl, game, itemNames, home: tmp, aiPlayers: aiDir, oneObjectFn: oneObject,
      openSession: () => ({
        async say() {
          return { ok: true, text: JSON.stringify({ crops: [{ seed: 'HeartBerrySeed', tiles: 10 }], expand: { need_tiles: 30, prefer_grounds: ['없는바닥'], why: '확장' }, why: 'bad' }) };
        },
      }),
    });
    assert.equal(rMapFail.ok, false);
    assert.equal(rMapFail.error, 'parse');
    assert.equal(rMapFail.raw, '');

    // (g) farmPlan.way standalone override clears upperStrategy.model/byMember, timeoutSec clamped to 240, way<->model mismatch caught
    const ovrCfg = {
      upperStrategy: { way: 'anthropic-api', model: 'claude-opus-5-6', byMember: { claude: { way: 'claude-cli', model: 'claude-sonnet-5-5' } } },
      farmPlan: { way: 'gemini-api', timeoutSec: 360 },
    };
    const entryOvr = resolveFarmPlanEntry('claude', ovrCfg, tbl);
    assert.equal(entryOvr.way, 'gemini-api');
    assert.equal(entryOvr.model, 'gemini-4-neon');
    assert.equal(entryOvr.timeoutSec, 240);
    assert.doesNotThrow(() => checkFarmPlanConfig(ovrCfg, tbl));
    assert.throws(() => checkFarmPlanConfig({ farmPlan: { way: 'gemini-api', model: 'claude-opus-5-6' } }, tbl));

    // (h) cook_sim >20 pairs count/omitted note, ingredients alias rejected, Korean trigger/dig_off/prev_plan.beds done, brief small-farm stuck rule
    const manyPairs = Array.from({ length: 22 }, () => ['원기 베리', '폭탄 후추']);
    const manySim = runFarmToolCall({ tool: 'cook_sim', pairs: manyPairs }, { game, openView, itemNames });
    assert.equal(manySim.ok, true);
    assert.equal(manySim.count, 20);
    assert.ok(manySim.text.includes('외 2쌍 생략'));
    const aliasSim = runFarmToolCall({ tool: 'cook_sim', ingredients: ['원기 베리', '폭탄 후추'] }, { game, openView, itemNames });
    assert.equal(aliasSim.ok, false);

    const locTurn = buildFarmFirstTurn({
      snap: {
        ...snap,
        trigger: 'F2 new seed HeartBerrySeed',
        expand_status: 'stuck',
        expand_why: 'dig_off',
        prev_plan: { crops: [{ seed: 'HeartBerrySeed', tiles: 10 }], beds: [{ seed: 'HeartBerrySeed', ground: 'Dirt', rects: [[0, 0, 2, 2]], done: 6 }] },
      },
      world: W, game, itemNames, aiPlayers: aiDir, openView,
    });
    assert.ok(locTurn.includes('F2 new seed 원기 베리 씨앗') && !locTurn.includes('HeartBerrySeed'));
    assert.ok(locTurn.includes('기지 땅 파기 설정 꺼짐') && !locTurn.includes('dig_off'));
    assert.ok(locTurn.includes('완료 6칸'));
    assert.ok(loadFarmBrief().includes('stuck') && loadFarmBrief().includes('1칸 이상'));

    // (i) createJudge logs tool_call_names and has_expand for farm_plan
    const judgeLogs = [];
    let jTurn = 0;
    const judgeFn = createJudge({
      MEMBERS: { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } },
      cfg: { aiPlayers: aiDir },
      table: tbl,
      llm: {
        wayStatus: () => ({ way: 'claude-cli', ready: true }),
        open: () => ({
          async say() {
            jTurn++;
            if (jTurn === 1) return { ok: true, text: JSON.stringify({ tool_calls: [{ tool: 'cook_sim', pairs: [['원기 베리', '폭탄 후추']] }] }), usage: { input: 50, output: 10, reasoning: 11 } };
            return {
              ok: true,
              text: JSON.stringify({
                crops: [{ seed: '원기 베리 씨앗', tiles: 10 }],
                keep_seeds: [],
                expand: { need_tiles: 30, prefer_grounds: ['돌 바닥'], why: '확장' },
                why: '로그 확인',
              }),
              usage: { input: 60, output: 20, reasoning: 31 },
            };
          },
        }),
      },
      game, itemNames, home: tmp, aiPlayers: aiDir, busy: new Set(), preflight: {}, log: (o) => judgeLogs.push(o),
    });
    const jRes = await judgeFn({
      member: 'claude', world: W, kind: 'farm_plan', base: { id: 'base', x: 0, y: 0 },
      map_text: 'placeholder', map_hash: 'h1', prompt_rev: 1, farm_snapshot: snap,
    });
    assert.equal(jRes.status, 200);
    assert.equal(jRes.out.ok, true);
    assert.equal(judgeLogs.length, 1);
    assert.deepEqual(judgeLogs[0].tool_call_names, ['cook_sim']);
    assert.equal(judgeLogs[0].has_expand, true);
    assert.equal(judgeLogs[0].usage.reasoning, 42);
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});

test('4. strategy-store, strategy & hub: no facilities.farm, [중추 방침] 1-line, standalone hub_request -> hub farm_request -> hubReply & farmApplied ACK', async () => {
  // normalizeHubOut checks
  assert.equal(normalizeHubOut(null), null);
  assert.equal(normalizeHubOut({ at: 0, why: 'x' }), null);
  assert.equal(normalizeHubOut({ at: 100, why: '   ' }), null);
  assert.deepEqual(
    normalizeHubOut({ at: 12345, why: '  재편 필요  ', host_directed: true, host_unix: 1798400100, host_token: '1798400100:abcd1234' }),
    { at: 12345, why: '재편 필요', host_directed: true, host_unix: 1798400100, host_token: '1798400100:abcd1234' },
  );
  assert.equal(normalizeHubOut({ at: 12345, why: '가'.repeat(300) }).why.length, 240);

  // parseStrategyJson: standalone hub_request passes hasAuxFinalFields & invalidFinal=false; old farm_request is rejected
  assert.equal(parseStrategyJson(JSON.stringify({ farm_request: { why: '구 칸' } })), null);
  const parsedOnly = parseStrategyJson(JSON.stringify({ hub_request: { why: '보스전 대비 방어·원거리 요리 비축', host_directed: true } }));
  assert.ok(parsedOnly);
  assert.equal(parsedOnly.invalidFinal, false);
  assert.deepEqual(parsedOnly.hubRequest, { why: '보스전 대비 방어·원거리 요리 비축', hostDirected: true });
  const parsedEmpty = parseStrategyJson(JSON.stringify({ keep_goal: true, hub_request: { why: '   ' } }));
  assert.equal(parsedEmpty.hubRequest, null);

  // extractSnapshot & formatStateDelta: facilities.farm is absent; hubPolicy renders [중추 방침] on Turn 1 and [중추 방침 변경] on Turn 2+
  const snap1 = extractSnapshot({
    state: {
      world: {
        farm: {
          plots: 24, ripe: 3, growing: 15, empty: 6, water_can: true, next_ripe_s: 120,
          plan: 'HeartBerrySeed 12칸, CarrockSeed 12칸',
          seeds: 'HeartBerrySeed 4',
          seeds_in_chests: 'CarrockSeed 8',
          dry: 2,
          tile_fails: 'CarrockSeed 바닥 부족',
        },
      },
    },
  }, { hubPolicy: '원정 제외: 흙 블록(<300) | 밭: 원기 베리·돌당근 유지' });
  assert.equal('farm' in snap1.facilities, false);
  assert.equal(snap1.facilities.farm, undefined);
  assert.equal(snap1.hubPolicy, '원정 제외: 흙 블록(<300) | 밭: 원기 베리·돌당근 유지');
  const t1Text = formatStateDelta(snap1, null);
  assert.ok(t1Text.includes('[중추 방침]\n원정 제외: 흙 블록(<300) | 밭: 원기 베리·돌당근 유지'));
  assert.equal(formatStateDelta(snap1, snap1).includes('[중추 방침 변경]'), false);
  const snap2 = { ...snap1, hubPolicy: '원정 제외: 흙 블록(<300) | 자동 해제됨: 구리 광석' };
  const t2Text = formatStateDelta(snap2, snap1);
  assert.ok(t2Text.includes('[중추 방침 변경]\n원정 제외: 흙 블록(<300) | 자동 해제됨: 구리 광석'));

  // Full flow: standalone hub_request -> atomic hub_out & immediate drain into hub inbox -> hub commits farm_request -> hubReply -> farmApplied ACK cleanup
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'farm-hub-flow-'));
  try {
    const store = createStrategyStore({ root: tmp });
    // Legacy farm_out on disk is ignored on read and removed on next commit
    fs.mkdirSync(path.join(tmp, W, 'claude'), { recursive: true });
    fs.writeFileSync(path.join(tmp, W, 'claude', 'strategy-state.json'), JSON.stringify({
      v: 1,
      rev: 1,
      latest_brief: { id: 's1', rev: 1, goal: '탐험', roadmap: [], why: '', done_when: '', cautions: [], free: '' },
      farm_out: { at: 5000, why: '구 필드' },
    }, null, 1));
    assert.equal(store.ensureDurableState(W, 'claude').state.farm_out, undefined);

    const logsDir = path.join(tmp, 'logs');
    fs.mkdirSync(logsDir, { recursive: true });
    const cfg = { upperStrategy: { on: true, members: ['claude'], way: 'anthropic-api', model: 'claude-opus-5-6', effort: 'medium' } };
    const table = makeTable({});

    let hubPromptSeen = '';
    let hubAnswer = {
      skip: [{ item: '진흙 블록', resume_below: 200, why: '창고 과잉' }],
      farm_request: { why: '돌당근 비중 확대 필요' },
      summary: '원정 제외: 진흙 블록(<200) | 밭: 돌당근 비중 확대 요청',
    };
    const hub = createHub({
      root: tmp,
      logsDir,
      home: tmp,
      cfg,
      table,
      game,
      itemNames,
      llmCall: async ({ turn }) => {
        hubPromptSeen = turn;
        return { ok: true, text: JSON.stringify(hubAnswer), usage: { input: 60, output: 25 } };
      },
      wayReady: () => ({ ready: true }),
      lastingOn: () => false,
    });

    let stratTurnSeen = '';
    let stratAnswer = { hub_request: { why: '보스전 대비 돌당근 요리 작물 재편 건의', host_directed: false } };
    const strategy = createStrategy({
      root: tmp,
      logsDir,
      home: tmp,
      cfg,
      table,
      game,
      itemNames,
      hub,
      llmCall: async ({ turn }) => {
        stratTurnSeen = turn;
        return { ok: true, text: JSON.stringify(stratAnswer), usage: { input: 50, output: 20 } };
      },
      wayReady: () => ({ ready: true }),
      lastingOn: () => false,
    });

    const mkFrozen = () => freezeStrategyInput({
      ctx: null,
      side: {
        world: {
          known: true,
          farm: { hasWork: true, deep: { applied: 0, cooldown_left_s: 0, expand_status: 'none', expand_why: '', plan_why: '기존 이유', plan_at: 1700000000 } },
        },
      },
      game, itemNames, root: tmp, world: W, member: 'claude', memberName: 'Claude',
      report: {
        wake: { trigger: 'periodic' },
        timeline: [],
        state: {
          work: {},
          body: { me: { hp: '100/100', hunger: 80, tile: '0,0', bag: {} } },
          world: { farm: { plots: 20, ripe: 2, growing: 10, empty: 8, water_can: true, next_ripe_s: 90, plan: 'HeartBerrySeed 10칸', dry: 1 } },
        },
      },
      reportId: 10,
      reasons: ['periodic'],
      lastingEnabled: false,
      hubPolicy: hub.summaryForMember(W, 'claude'),
    });

    const run1 = await strategy.runOnce(mkFrozen(), { sync: true });
    assert.equal(run1.ok, true, `standalone hub_request runOnce failed: ${JSON.stringify(run1)}`);
    assert.ok(stratTurnSeen.includes('[중추 방침]\n기지 중추 초기 점검 대기 중'));
    assert.equal(stratTurnSeen.includes('기존 이유'), false, 'member strategy prompt must not include farm_deep 11 fields');
    assert.equal('farm_request' in strategy.deepReply({ world: W, member: 'claude', applied: 0 }), false);

    // hub_out was atomically saved and immediately drained into hub-state.json inbox (leaving hub_out === null)
    const stAfterDrain = store.ensureDurableState(W, 'claude').state;
    assert.equal(stAfterDrain.hub_out, null);
    assert.equal(stAfterDrain.farm_out, undefined);
    const hubStateBeforeRun = hub.store.readState(W).state;
    assert.equal(hubStateBeforeRun.inbox.length, 1);
    assert.equal(hubStateBeforeRun.inbox[0].member, 'claude');
    assert.equal(hubStateBeforeRun.inbox[0].why, '보스전 대비 돌당근 요리 작물 재편 건의');

    // Feed live report + world_facts.hub(stock_ready: true) so hub runs initial turn and commits farm_request
    hub.afterPlan({
      world: W,
      member: 'claude',
      report: {
        state: {
          world: { farm: { plots: 20, ripe: 2, growing: 10, empty: 8, water_can: true, plan: 'HeartBerrySeed 10칸', dry: 1 } },
        },
      },
      side: {
        world: {
          known: true,
          farm: { hasWork: true, deep: { applied: 0, cooldown_left_s: 0, expand_status: 'stuck', expand_why: 'dig_off', plan_why: '기존 이유', plan_at: 1700000000 } },
          hub: { appliedRev: 0, released: [], stockReady: true, sharedStock: { WallDirtBlock: 600 }, gearNeeded: [] },
        },
      },
    });
    const hubRunRes = await hub.waitForIdle(W);
    assert.equal(hubRunRes?.ok, true);
    assert.ok(hubPromptSeen.includes('보스전 대비 돌당근 요리 작물 재편 건의'));
    assert.ok(hubPromptSeen.includes('기지 땅 파기 설정 꺼짐'));
    assert.ok(hubPromptSeen.includes('원기 베리 씨앗 10칸'));

    const hReply0 = hub.hubReply({ world: W, appliedRev: 0, farmApplied: 0 });
    assert.equal(hReply0.on, true);
    assert.equal(hReply0.rev, 1);
    assert.deepEqual(hReply0.skip, [{ item: 'WallDirtBlock', resume_below: 200 }]);
    assert.equal(hReply0.farm_request?.why, '돌당근 비중 확대 필요');
    const reqAt = hReply0.farm_request.at;
    assert.ok(reqAt > 0);

    // Once mod reports appliedRev === 1 and farmApplied >= reqAt, hubReply omits skip & farm_request and afterPlan clears farm_out on disk
    const hReplyAck = hub.hubReply({ world: W, appliedRev: 1, farmApplied: reqAt });
    assert.deepEqual(hReplyAck, { on: true, rev: 1 });

    hub.afterPlan({
      world: W,
      member: 'claude',
      report: { state: { world: {} } },
      side: {
        world: {
          known: true,
          farm: { hasWork: false, deep: { applied: reqAt } },
          hub: { appliedRev: 1, released: [], stockReady: true, sharedStock: { DirtBlock: 600 }, gearNeeded: [] },
        },
      },
    });
    assert.equal(hub.store.readState(W).state.farm_out, null);
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});

test('classifyChestItems includes non-food crop harvests (Fiber, Wood)', () => {
  const cls = classifyChestItems(game, {
    HeartBerry: 10,
    Fiber: 1478,
    Wood: 250,
  }, null);
  const cropIds = cls.crops.map((x) => x.id);
  assert.ok(cropIds.includes('HeartBerry'));
  assert.ok(cropIds.includes('Fiber'), 'GrubKapokSeed harvest Fiber must be included in chest crops');
  assert.ok(cropIds.includes('Wood'), 'RootSeed harvest Wood must be included in chest crops');
});
