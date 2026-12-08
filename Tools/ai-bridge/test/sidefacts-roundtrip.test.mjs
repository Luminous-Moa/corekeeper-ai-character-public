// sidefacts-roundtrip.test.mjs — runs the real C# BridgeJson serializers via CoreTests.dll --sidefacts-dump
// and verifies that all five JS bridge readers (goal, gear, stock, vitals, world) round-trip both normal
// boundary payloads and null contracts cleanly.
// Run: node Tools/ai-bridge/test/sidefacts-roundtrip.test.mjs
import { execFileSync } from 'node:child_process';
import { buildCoreTests } from './core-build.mjs';
import { GOAL_FACTS_V, readGoalFacts } from '../goalfacts.mjs';
import { GEAR_FACTS_V, readGearFacts } from '../gearfacts.mjs';
import { STOCK_V, readStock, inKnow, stationsOf, baseChestKeys } from '../stock.mjs';
import { VITALS_FACTS_V, readVitalsFacts, openGraves, lastFightEnemy, lastFellTile, lastDownKiller } from '../vitalsfacts.mjs';
import { WORLD_FACTS_V, readWorldFacts, smeltOf } from '../worldfacts.mjs';
import { findGame } from '../memory.mjs';
import { retrieve, viewForCall, loadTable } from '../select-retrieve.mjs';
import { stockFrom } from './stock-fixture.mjs';
import * as kg from '../../knowledge/kg.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => {
  checks++;
  if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); }
  else console.log(`  [OK] ${what}`);
};

const dll = buildCoreTests();
const rawOut = execFileSync('dotnet', [dll, '--sidefacts-dump'], { encoding: 'utf8' }).trim();
let dump = null;
try { dump = JSON.parse(rawOut); }
catch (e) { ok(false, 'SF0 C# --sidefacts-dump emits valid JSON', e.message); }

if (dump) {
  const { ok_cases: okc, edge_cases: edge, null_cases: nul } = dump;
  ok(okc && edge && nul
    && okc.goal?.v === GOAL_FACTS_V
    && okc.gear?.v === GEAR_FACTS_V
    && okc.stock?.v === STOCK_V
    && okc.vitals?.v === VITALS_FACTS_V
    && okc.world?.v === WORLD_FACTS_V,
    'SF1 all 5 C# BridgeJson producers emit matching schema versions (goal v3, gear v2, stock v2, vitals v1, world v3)');

  // ---- 1. goal_facts (AIReportGoal.BridgeJson <-> readGoalFacts)
  const g = readGoalFacts(okc.goal);
  ok(g.known && g.warning === ''
    && g.now?.do === 'maintain' && g.now.item === 'CopperMiningPick' && g.now.count === 1
    && g.now.count_is === 'make' && g.now.mode === 'repair' && g.now.slot === 3
    && g.last?.do === 'smelt' && g.last.item === 'CopperBar' && g.last.mode === 'put' && g.last.slot === -1
    && g.plan.length === 3
    && g.plan[0].at === 'next' && g.plan[0].slot === -1 && g.plan[0].where === 'station:Furnace@3,0 "quoted"\\dir'
    && g.plan[1].at === 'held' && g.plan[1].do === 'maintain' && g.plan[1].mode === 'repair' && g.plan[1].slot === 5
    && g.plan[2].at === 'left' && g.plan[2].do === 'craft' && g.plan[2].item === 'CopperHelm' && g.plan[2].slot === -1
    && g.orders.size === 2
    && g.orders.get(11)?.state === '받음' && g.orders.get(11)?.goal?.do === 'maintain' && g.orders.get(11)?.goal?.count === 1
    && g.orders.get(12)?.state === '진행중' && g.orders.get(12)?.goal === null,
    'SF2 AIReportGoal.BridgeJson round-trips maintain wire kind, escaped special chars, next/held/left steps with slot, and orders',
    JSON.stringify(g));

  const gIdle = readGoalFacts(edge.goal_idle);
  ok(gIdle.known && gIdle.warning === '' && gIdle.now === null && gIdle.last === null && gIdle.plan.length === 0 && gIdle.orders.size === 0,
    'SF2b AIReportGoal.BridgeJson idle case (now:null, last:null) round-trips cleanly');

  // ---- 2. gear_facts (AIReportGear.BridgeJson <-> readGearFacts)
  const gr = readGearFacts(okc.gear);
  ok(gr.known && gr.warning === ''
    && gr.hand.item === 'CopperMiningPick' && gr.hand.slot === 0 && gr.hand.wear === 'worn' && gr.hand.worn && !gr.hand.broken
    && gr.worn.length === 1 && gr.worn[0] === 'CopperMiningPick'
    && gr.usablePicks === 1
    && gr.brokenSlots.size === 2 && gr.brokenSlots.has(2) && gr.brokenSlots.has(5)
    && gr.hasDamagedGear === true
    && gr.alert.has && gr.alert.trigger === 'gear_broken' && gr.alert.items[0] === 'WoodMiningPick'
    && gr.repairStation.known && gr.repairStation.x === 6 && gr.repairStation.y === -4 && !gr.repairStation.inBag && gr.repairStation.inBase
    && gr.maintainOptions.shown && gr.maintainOptions.count === 2
    && gr.maintenance.hasPending && gr.maintenance.pendingKind === 'repair' && gr.maintenance.hasSalvage && !gr.maintenance.hasRepair
    && gr.shortages?.mode === 'repair' && gr.shortages.item === 'WoodMiningPick' && gr.shortages.slot === 2
    && gr.shortages.list.length === 1 && gr.shortages.list[0].item === 'ScrapParts' && gr.shortages.list[0].lack === 3
    && gr.firstRepair.shown && gr.firstRepair.field === 'first_repair',
    'SF3 AIReportGear.BridgeJson round-trips worn hand, usable picks, broken bag slots, repair station, shortages, and first_repair',
    JSON.stringify(gr));

  const grBroken = readGearFacts(edge.gear_broken);
  const grReadFailed = readGearFacts(edge.gear_read_failed);
  ok(grBroken.known && grBroken.warning === ''
    && grBroken.hand.wear === 'broken' && grBroken.hand.broken && !grBroken.hand.worn
    && grBroken.hasDamagedGear === false
    && !grBroken.repairStation.known && grBroken.repairStation.inBag && grBroken.shortages === null
    && grReadFailed.known && grReadFailed.warning === '' && grReadFailed.hasDamagedGear === null,
    'SF3b AIReportGear.BridgeJson broken hand, unknown repair station, and Inventory=null (has_damaged_gear:null) round-trip cleanly');

  // ---- 3. stock (AIReportStock.BridgeJson <-> readStock)
  const st = readStock(okc.stock);
  const rawScopes = okc.stock.scopes || {};
  const knowOre = inKnow(st, 'CopperOre');
  const baseKeys = baseChestKeys(okc.stock);
  ok(st.has && st.warning === ''
    && st.know.items.CopperOre === 18 && st.know.items.Wood === 40
    && st.know.unseen.length === 1 && st.know.unseen[0].at[0] === 8 && st.know.unseen[0].at[1] === -6
    && knowOre.total === 18 && knowOre.noway.length === 1 && knowOre.noway[0].n === 5
    && rawScopes['base:base']?.read_ago_s === 0 && rawScopes['base:base']?.stale === false
    && rawScopes['near:station:Furnace@3,0']?.label === '시설 10칸 안 상자'
    && st.outsideLines.length === 1 && st.outsideLines[0].line === 2 && st.outsideLines[0].items.TinOre === 7
    && stationsOf(st, 'Furnace')[0] === 'station:Furnace@3,0'
    && stationsOf(st, 'CookingPot')[0] === '화면에 보임'
    && baseKeys?.size === 1 && baseKeys.has('2,1') && !baseKeys.has('-20,15'),
    'SF4 AIReportStock.BridgeJson round-trips know/base/near scopes, clamped read_ago_s, unseen/noway, outside_lines, stations, and chests',
    JSON.stringify(st));

  // ---- 4. vitals_facts (AIReportVitals.BridgeJson <-> readVitalsFacts)
  const vt = readVitalsFacts(okc.vitals);
  const graves = openGraves(vt);
  ok(vt.known && vt.warning === ''
    && vt.hp.now === 45 && vt.hp.max === 120
    && vt.tile?.[0] === -5 && vt.tile?.[1] === 12
    && vt.canRecoverGrave === true
    && vt.fights.length === 1 && vt.lastFightDowns === 1 && lastFightEnemy(vt) === 'Slime'
    && vt.downs.length === 1 && lastDownKiller(vt) === 'Slime'
    && vt.losses.length === 1 && lastFellTile(vt) === 'tile:-4,11'
    && graves.length === 1 && graves[0].at === 'tile:-4,11' && graves[0].itemsCount === 7
    && vt.openRequests.length === 1 && vt.openRequests[0].grave === 'tile:-4,11' && vt.openRequests[0].heard === true,
    'SF5 AIReportVitals.BridgeJson round-trips hp/tile, can_recover_grave, fights, downs, open graves, and open_requests',
    JSON.stringify(vt));

  // ---- 5. world_facts (AIReportWorld.BridgeJson <-> readWorldFacts)
  const wf = readWorldFacts(okc.world);
  const cb = smeltOf(wf, 'CopperBar');
  ok(wf.known && wf.warning === ''
    && wf.smelt.hasAlert && wf.smelt.hasOverlap && !wf.smelt.hasDeferred
    && wf.smelt.stations.length === 2
    && wf.smelt.stations.some((s) => s.key === 'station:Furnace@3,0' && s.pending === 5 && s.outNow === 1 && s.leftS === 19)
    && wf.smelt.stations.some((s) => s.key === 'station:Furnace@70,0' && s.pending === 1 && s.leftS === 0 && !s.doneEst)
    && !wf.smelt.stations.some((s) => s.key === 'station:Furnace@99,0')
    && cb.pending === 6 && cb.out === 1 && cb.secs === 19
    && wf.cook.hasOutput === true
    && wf.food.hunger === 68
    && wf.farm.hasWork === true
    && wf.experience.recent.length === 2
    && wf.experience.recent[0].i === 1 && wf.experience.recent[0].kind === 'maintain' && wf.experience.recent[0].item === 'CopperMiningPick' && !wf.experience.recent[0].done
    && wf.experience.recent[1].i === 2 && wf.experience.recent[1].kind === 'smelt' && wf.experience.recent[1].item === 'CopperBar' && wf.experience.recent[1].agoS === 0 && wf.experience.recent[1].done,
    'SF6 AIReportWorld.BridgeJson round-trips smelt stations (including 7th observed, excluding FromLoadOnly), cook, food, farm.has_work, and experience.recent',
    JSON.stringify(wf));

  // ---- 6. Null contracts across all 5 producers
  const gNull = readGoalFacts(nul.goal);
  const grNull = readGearFacts(nul.gear);
  const vtNull = readVitalsFacts(nul.vitals);
  const wfNull = readWorldFacts(nul.world);
  ok(nul.goal?.v === 0 && !gNull.known && gNull.warning.length > 0
    && nul.gear?.v === 0 && !grNull.known && grNull.warning.length > 0
    && nul.vitals?.v === 0 && !vtNull.known && vtNull.warning.length > 0
    && nul.world?.v === 0 && !wfNull.known && wfNull.warning.length > 0,
    'SF7 null inputs for goal/gear/vitals/world emit {"v":0} and parse as known:false with non-empty warnings');

  const stNull = readStock(nul.stock);
  ok(nul.stock?.v === STOCK_V
    && Object.keys(nul.stock.scopes || {}).length === 0
    && Array.isArray(nul.stock.outside_lines) && nul.stock.outside_lines.length === 0
    && Array.isArray(nul.stock.stations) && nul.stock.stations.length === 0
    && Array.isArray(nul.stock.chests) && nul.stock.chests.length === 0
    && !stNull.has && stNull.warning.includes('has no know scope'),
    'SF8 null input for AIReportStock.BridgeJson emits the empty v2 contract and readStock marks has:false with warning');

  // ---- 7. C# -> JS cross-side held maintenance shortage carry & slot/mode isolation
  const { game } = findGame();
  if (!game) {
    ok(false, 'SF9 C#->JS held maintenance shortage round-trip requires KG_DATA');
  } else {
    const table = loadTable();
    const id = (n) => +game.byName.get(n).slice(2);
    const known = { seenId: ['WoodenWorkBench', 'Furnace', 'CopperOre', 'Wood', 'CopperBar'].map(id), heldId: ['WoodMiningPick'].map(id), tiles: [], dropSrc: [], dropItem: [] };
    const report = {
      trigger: 'periodic',
      goal_now: { text: 'Wood 5개 모으기', by: 'me', count: 5 },
      step: null,
      plan: null,
      host_order: null,
      host_orders_open: [],
      experience: { running: null },
      me: { hp: '100/100', hunger: 80, hand: 'CopperMiningPick', tile: '-40,14', bag: { Wood: 2, CopperMiningPick: 2, WoodMiningPick: 1 }, gear: '' },
      inventory_actions: {
        bag_slots: [
          { slot: 0, item: 'CopperMiningPick', variation: 0, state: '새것(내구도 400/400)', count: 1 },
          { slot: 5, item: 'WoodMiningPick', variation: 0, state: '부서짐(내구도 0/최대 200)', count: 1 },
          { slot: 14, item: 'CopperMiningPick', variation: 0, state: '닳음(내구도 60/400, 15%)', count: 1 },
        ],
      },
      places: ['base 기지 (-32,32), 20칸', 'station:SalvageAndRepairStation@-40,15 본 제작대, 1칸'],
      chests: ['InventoryChest (-32,30) 18칸: 1분 전에 열었을 때 빈 칸 2/18, 든 것 ScrapPart 11'],
    };
    const runWith = (gearJson) => retrieve(report, {
      game,
      view: viewForCall(game, kg.openView(game, known), report),
      table,
      stock: stockFrom(report),
      goalFacts: edge.held_maint_goal,
      gearFacts: gearJson,
    });
    const matchGear = readGearFacts(edge.held_maint_gear_match);
    const wrongSlotGear = readGearFacts(edge.held_maint_gear_wrong_slot);
    const wrongModeGear = readGearFacts(edge.held_maint_gear_wrong_mode);
    const rMatch = runWith(edge.held_maint_gear_match);
    const rWrongSlot = runWith(edge.held_maint_gear_wrong_slot);
    const rWrongMode = runWith(edge.held_maint_gear_wrong_mode);
    const candLine = rMatch.hostKnow.find((l) => l.startsWith('가방의 장비')) || '';
    ok(matchGear.known && matchGear.shortages?.slot === 14 && matchGear.shortages?.mode === 'repair'
      && rMatch.lack.join() === 'ScrapPart'
      && /^모드가 모자란다고 본 재료 폐품 조각\(ScrapPart\)/.test(rMatch.hostKnow[0] || '')
      && /slot 5 WoodMiningPick/.test(candLine) && !/slot 14 /.test(candLine),
      'SF9a C#->JS held repair slot 14 under running gather emits ScrapPart shortage line and excludes slot 14 from salvage candidates',
      JSON.stringify({ lack: rMatch.lack, hostKnow: rMatch.hostKnow }));
    ok(wrongSlotGear.known && wrongSlotGear.shortages === null && rWrongSlot.lack.length === 0
      && wrongModeGear.known && wrongModeGear.shortages === null && rWrongMode.lack.length === 0,
      'SF9b C#->JS held repair slot 14 drops stale shortage from different slot or upgrade mode',
      JSON.stringify({ wrongSlot: wrongSlotGear.shortages, wrongMode: wrongModeGear.shortages }));
  }
}

console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
