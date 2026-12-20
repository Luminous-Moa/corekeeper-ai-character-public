// sidefacts-roundtrip.test.mjs — runs the real C# BridgeJson serializers via CoreTests.dll --sidefacts-dump
// and verifies that all five JS bridge readers (goal, gear, stock, vitals, world) round-trip both normal
// boundary payloads and null contracts cleanly.
// Run: node Tools/ai-bridge/test/sidefacts-roundtrip.test.mjs
import { execFileSync } from 'node:child_process';
import { buildCoreTests } from './core-build.mjs';
import { GOAL_FACTS_V, readGoalFacts } from '../goalfacts.mjs';
import { EVENTS_FACTS_V, readEventsFacts } from '../eventsfacts.mjs';
import { GEAR_FACTS_V, readGearFacts } from '../gearfacts.mjs';
import { STOCK_V, readStock, inKnow, stationsOf, baseChestKeys } from '../stock.mjs';
import { VITALS_FACTS_V, readVitalsFacts, openGraves, lastFightEnemy, lastFellTile, lastDownKiller } from '../vitalsfacts.mjs';
import { WORLD_FACTS_V, readWorldFacts, smeltOf } from '../worldfacts.mjs';
import { OBS_FACTS_V, readObsFacts } from '../obsfacts.mjs';
import { situationText, situationState, codeQueries, fallbackQueries } from '../front.mjs';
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
    && okc.events?.v === EVENTS_FACTS_V
    && okc.gear?.v === GEAR_FACTS_V
    && okc.stock?.v === STOCK_V
    && okc.vitals?.v === VITALS_FACTS_V
    && okc.world?.v === WORLD_FACTS_V,
    'SF1 all 6 C# BridgeJson producers emit matching schema versions (goal v6, events v2, gear v2, stock v2, vitals v1, world v5)');

  // ---- 1. goal_facts (AIReportGoal.BridgeJson v6 <-> readGoalFacts)
  const g = readGoalFacts(okc.goal);
  ok(g.known && g.warning === ''
    && g.now?.do === 'maintain' && g.now.item === 'CopperMiningPick' && g.now.count === 1
    && g.now.mode === 'repair' && g.now.slot === 3 && !('count_is' in okc.goal.now)
    && g.last?.do === 'smelt' && g.last.item === 'CopperBar' && g.last.mode === 'put'
    && g.last.where === 'station:Furnace@3,0' && g.last.slot === -1
    && g.last.outcome === 'cancelled' && g.last.in_timeline === true
    && !('ptr_pre' in okc.goal.last) && !('ptr_post' in okc.goal.last)
    && g.last.answer_report === 12
    && g.last.move_blocked === false && Array.isArray(g.last.items) && g.last.items.length === 0
    && g.stopped?.at_do === 'gather' && g.stopped.at_item === 'Wood' && g.stopped.answer_report === 12
    && !('ptr_pre' in okc.goal.stopped) && !('ptr_post' in okc.goal.stopped)
    && g.stopped.move_blocked === false && Array.isArray(g.stopped.items) && g.stopped.items.length === 0
    && Array.isArray(g.shown_fail_refs)
    && g.plan_now === null
    && g.recent_first?.do === 'gather' && g.recent_first.item === 'Wood'
    && g.last_decision?.report === 12 && g.last_decision.head === 'hold gather Wood 10, 호스트 지시 defer' && g.last_decision.why === '원문 why'
    && !('decision' in okc.goal.last_decision) && !('order' in okc.goal.last_decision) && !('steps' in okc.goal.last_decision)
    && g.plan.length === 3
    && g.plan[0].at === 'next' && g.plan[0].slot === -1 && !('where' in okc.goal.plan[0])
    && g.plan[1].at === 'held' && g.plan[1].do === 'maintain' && g.plan[1].mode === 'repair' && g.plan[1].slot === 5
    && g.plan[2].at === 'left' && g.plan[2].do === 'craft' && g.plan[2].item === 'CopperHelm' && g.plan[2].slot === -1
    && g.plan.every((s) => s.at !== 'now')
    && g.latest_order_id === 12 && g.orders.size === 2
    && g.orders.get(11)?.state === '받음' && g.orders.get(11)?.is_cmd === true && g.orders.get(11)?.ago_s === 3 && g.orders.get(11)?.unix === 1733500039 && g.orders.get(11)?.goal?.do === 'maintain'
    && g.orders.get(12)?.state === '진행중' && g.orders.get(12)?.is_cmd === false && g.orders.get(12)?.goal === null,
    'SF2 AIReportGoal.BridgeJson v6 round-trips now/last(where,outcome,in_timeline)/stopped/shown_fail_refs/plan_now/recent_first/last_decision/plan/orders',
    JSON.stringify({ raw: okc.goal, parsed: g }));

  const gIdle = readGoalFacts(edge.goal_idle);
  ok(gIdle.known && gIdle.warning === '' && gIdle.now === null && gIdle.last === null && gIdle.stopped === null && gIdle.shown_fail_refs.length === 0 && gIdle.plan_now === null && gIdle.recent_first === null && gIdle.last_decision === null && gIdle.plan.length === 0 && gIdle.latest_order_id === 0 && gIdle.orders.size === 0,
    'SF2b AIReportGoal.BridgeJson idle case (now:null, last:null, stopped:null, plan_now:null) round-trips cleanly');

  if (edge.goal_v5_stops) {
    const { game: gGame } = findGame();
    const mkStalled = () => ({ wake: { trigger: 'goal_stalled' }, timeline: [], state: { work: {}, body: {}, world: {} }, recent: {} });
    const sFull = readGoalFacts(edge.goal_v5_stops.chest_full);
    const sApproach = readGoalFacts(edge.goal_v5_stops.chest_approach);
    const sCook = readGoalFacts(edge.goal_v5_stops.cook_stall);
    const sCraft = readGoalFacts(edge.goal_v5_stops.craft_short);
    const cqFull = JSON.stringify(codeQueries(mkStalled(), { game: gGame, goalFacts: edge.goal_v5_stops.chest_full }));
    const fqFull = JSON.stringify(fallbackQueries(mkStalled(), { game: gGame, goalFacts: edge.goal_v5_stops.chest_full }));
    const cqApproach = JSON.stringify(codeQueries(mkStalled(), { game: gGame, goalFacts: edge.goal_v5_stops.chest_approach }));
    const cqCook = JSON.stringify(codeQueries(mkStalled(), { game: gGame, goalFacts: edge.goal_v5_stops.cook_stall }));
    const cqCraft = JSON.stringify(codeQueries(mkStalled(), { game: gGame, goalFacts: edge.goal_v5_stops.craft_short }));
    ok(sFull.known && !sFull.last.move_blocked && !sFull.stopped.move_blocked
      && cqFull === '[{"q":"goal","key":"g:store:Wood"}]'
      && fqFull === '[{"q":"goal","key":"g:store:Wood"},{"q":"near","place":"here","radius":24,"show":["chest","station"]}]'
      && sApproach.known && sApproach.last.move_blocked && sApproach.stopped.move_blocked
      && cqApproach === '[{"q":"goal","key":"g:store:Wood"},{"q":"near","place":"here","radius":16,"show":["blocked","dead_end","avoid","down"]}]'
      && sCook.known && !sCook.last.move_blocked && JSON.stringify(sCook.last.items) === '["CookingPot"]'
      && cqCook === '[{"q":"goal","key":"g:cook:Mushroom"},{"q":"about","target":"CookingPot"}]'
      && sCraft.known && !sCraft.last.move_blocked && cqCraft.includes('{"q":"about","target":"CopperBar"}') && cqCraft.includes('{"q":"about","target":"Wood"}'),
      'SF2c C# -> goal_facts v6 -> front.mjs round-trip: chest full, chest approach move_blocked, CookingPot, craft shortage',
      JSON.stringify({ cqFull, fqFull, cqApproach, cqCook, cqCraft }));
  }

  // ---- 1b. events_facts (AIReportEvents.BridgeJson v2 chat-only <-> readEventsFacts) + 4-zone C#->JS round-trip (SF6b)
  const ev = readEventsFacts(okc.events);
  const evEmpty = readEventsFacts(edge.events_empty);
  ok(ev.known && ev.warning === ''
    && !('events' in okc.events)
    && ev.chat.length === 4
    && ev.chat.every((c) => Number.isInteger(c.id) && c.id > 0)
    && ev.chat[0].from === 'Luminous' && ev.chat[0].from_real === true && ev.chat[0].host === true && ev.chat[0].is_me === false && ev.chat[0].to_me === true
    && ev.chat[1].from === '호스트' && ev.chat[1].from_real === false && ev.chat[1].host === true
    && ev.chat[2].from === 'Claude' && ev.chat[2].is_me === true && ev.chat[2].to_me === false
    && ev.chat[3].from === 'ChatGPT' && ev.chat[3].host === false && ev.chat[3].is_me === false
    && evEmpty.known && evEmpty.chat.length === 0,
    'SF6a AIReportEvents.BridgeJson v2 (chat-only) round-trips chat ids, from_real/is_me/to_me, and empty edge case',
    JSON.stringify(ev));

  ok(Boolean(edge.four_zone_scene && typeof edge.four_zone_scene === 'object'),
    'SF6b-0 edge.four_zone_scene must be present in --sidefacts-dump');
  if (edge.four_zone_scene) {
    const fz = edge.four_zone_scene;
    const fzG = readGoalFacts(fz.goal_facts);
    const fzE = readEventsFacts(fz.events_facts, fz.report);
    const fzW = readWorldFacts(fz.world_facts);
    const fzS = readStock(fz.stock);
    const fzTx = situationText(fz.report, 'Claude', { goalFacts: fz.goal_facts });
    const fzSt = situationState(fz.report, { goalFacts: fz.goal_facts });
    ok(fz.report?.wake?.trigger === 'periodic' && Array.isArray(fz.report.timeline) && !!fz.report.state && !!fz.report.recent
      && fzG.known && fzE.known && fzW.known && fzS.has
      && fzTx.includes('계기: 정해진 때가 되어 하던 일을 다시 본다(periodic).')
      && fzSt.includes('계기: 정해진 때가 되어 하던 일을 다시 본다(periodic)')
      && !fzTx.includes('last_decision') && !fzSt.includes('why_ended'),
      'SF6b C# AIReportFourZone.Render + v6/v2/v5/v2 side facts round-trip cleanly into JS readers and front situation rendering',
      JSON.stringify({ g: fzG.warning, e: fzE.warning, w: fzW.warning, s: fzS.warning, fzTx, fzSt }));
  }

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
    && gr.firstRepair.shown && gr.firstRepair.field === 'first_repair_station',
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
    && st.hasChestDetail === true
    && typeof st.standing === 'string' && st.standing === 'base'
    && Array.isArray(st.baseLines) && st.baseLines.length === 1 && st.baseLines[0].base === 'base'
    && Array.isArray(st.baseBounds) && st.baseBounds.length === 1 && st.baseBounds[0].id === 'base'
    && st.targeted instanceof Set && st.targeted.has('-20,15')
    && Array.isArray(st.targetedTakes)
    && st.chests.length >= 2
    && st.chests[0].opened === true && st.chests[0].free === 10 && st.chests[0].slots === 18
    && st.chests[0].noway === false && st.chests[0].promptVisible === true
    && st.chests[0].role?.kind === 'groups' && st.chests[0].items?.CopperOre === 10
    && st.know.items.CopperOre === 18 && st.know.items.Wood === 40
    && st.know.unseen.length === 1 && st.know.unseen[0].at[0] === 8 && st.know.unseen[0].at[1] === -6
    && knowOre.total === 18 && knowOre.noway.length === 1 && knowOre.noway[0].n === 5
    && rawScopes['base:base'] && !('read_ago_s' in rawScopes['base:base']) && rawScopes['base:base'].stale === false
    && rawScopes['near:station:Furnace@3,0']?.label === '시설 10칸 안 상자'
    && st.outsideLines.length === 1 && st.outsideLines[0].line === 2 && st.outsideLines[0].items.TinOre === 7
    && stationsOf(st, 'Furnace')[0] === 'station:Furnace@3,0'
    && stationsOf(st, 'CookingPot')[0] === '화면에 보임'
    && baseKeys?.size === 1 && baseKeys.has('2,1') && !baseKeys.has('-20,15'),
    'SF4 AIReportStock.BridgeJson round-trips know/base/near scopes, extended v2 chest detail/bounds/targeted, outside_lines, stations, and chests',
    JSON.stringify(st));
  // an older body.stock v2 that still carries read_ago_s on a base scope reads the same
  const oldStock = structuredClone(okc.stock);
  oldStock.scopes['base:base'] = { label: oldStock.scopes['base:base'].label, summed: oldStock.scopes['base:base'].summed, read_ago_s: 0, ...oldStock.scopes['base:base'] };
  ok(JSON.stringify(readStock(oldStock)) === JSON.stringify(st) && JSON.stringify(baseChestKeys(oldStock) ? [...baseChestKeys(oldStock)] : null) === JSON.stringify(baseKeys ? [...baseKeys] : null),
    'SF4b an older body.stock with read_ago_s on base:base gives the same reading', JSON.stringify(oldStock.scopes['base:base']));
  // legacy 5-field v2 chests compatibility vs extended v2 detail separation
  const legacy5 = {
    v: 2,
    scopes: structuredClone(okc.stock.scopes),
    outside_lines: structuredClone(okc.stock.outside_lines),
    stations: structuredClone(okc.stock.stations),
    chests: (okc.stock.chests || []).map(({ key, id, x, y, base }) => ({ key, id, x, y, base })),
  };
  const stLegacy5 = readStock(legacy5);
  ok(stLegacy5.has && stLegacy5.warning === '' && stLegacy5.hasChestDetail === false
    && stLegacy5.chests.every((c) => c.promptVisible === true && c.opened === null && c.items === null)
    && stLegacy5.know.items.CopperOre === st.know.items.CopperOre,
    'SF4c legacy 5-field v2 stock stays fully compatible (has:true, hasChestDetail:false) alongside extended v2');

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
  // the members no reader takes are not sent; an older body that still has them reads the same
  const unread = { hp: ['has_regen_cd', 'regen_delay_s', 'regen_pct_5s', 'steady_regen', 'still_s', 'heal_foods'], top: ['fights_more', 'downs_more'],
    loss: ['ground_left', 'ground_near'], grave: ['recover_downs'], ask: ['asked_unix'] };
  const sentUnread = [
    ...unread.hp.filter((k) => k in (okc.vitals.hp || {})).map((k) => `hp.${k}`),
    ...unread.top.filter((k) => k in okc.vitals),
    ...(okc.vitals.losses || []).flatMap((l, i) => [...unread.loss.filter((k) => k in l), ...unread.grave.filter((k) => k in (l.grave || {})).map((k) => `grave.${k}`)].map((k) => `losses[${i}].${k}`)),
    ...(okc.vitals.open_requests || []).flatMap((r, i) => unread.ask.filter((k) => k in r).map((k) => `open_requests[${i}].${k}`)),
  ];
  ok(sentUnread.length === 0 && okc.vitals.losses?.length === 1 && okc.vitals.open_requests?.length === 1,
    'SF5b AIReportVitals.BridgeJson sends none of the 12 unread vitals members', sentUnread.join(', '));
  const oldVitals = structuredClone(okc.vitals);
  Object.assign(oldVitals.hp, { has_regen_cd: true, regen_delay_s: 3.5, regen_pct_5s: 2, steady_regen: 0.4, still_s: 125, heal_foods: [{ id: 'Carrot', n: 2, info: '체력 +10' }] });
  Object.assign(oldVitals, { fights_more: 4, downs_more: 2 });
  for (const l of oldVitals.losses) { l.grave.recover_downs = 3; l.ground_left = true; l.ground_near = 'tile:-4,11'; }
  for (const r of oldVitals.open_requests) r.asked_unix = 1700000185;
  const vtOld = readVitalsFacts(oldVitals);
  ok(JSON.stringify(openGraves(vtOld)) === JSON.stringify(graves) && lastFightEnemy(vtOld) === lastFightEnemy(vt) && lastFellTile(vtOld) === lastFellTile(vt)
    && lastDownKiller(vtOld) === lastDownKiller(vt) && vtOld.known === vt.known && vtOld.warning === vt.warning
    && JSON.stringify({ ...vtOld, losses: null, openRequests: null }) === JSON.stringify({ ...vt, losses: null, openRequests: null }),
    'SF5c an older body.vitals_facts with the 12 unread members reads the same (hp, tile, graves, fights, downs)', JSON.stringify(vtOld));

  // ---- 5. world_facts (AIReportWorld.BridgeJson <-> readWorldFacts)
  const wf = readWorldFacts(okc.world);
  const cb = smeltOf(wf, 'CopperBar');
  ok(wf.known && wf.warning === ''
    && wf.smelt.hasAlert && wf.smelt.hasOverlap && !wf.smelt.hasDeferred
    && wf.smelt.stations.length === 3
    && wf.smelt.unknownCount === 1
    && wf.smelt.stations.some((s) => s.key === 'station:Furnace@3,0' && !s.unknown && s.pending === 5 && s.outNow === 1 && s.leftS === 19)
    && wf.smelt.stations.some((s) => s.key === 'station:Furnace@70,0' && !s.unknown && s.pending === 1 && s.leftS === 0 && !s.doneEst)
    && wf.smelt.stations.some((s) => s.key === 'station:Furnace@5,-2' && s.unknown === true)
    && !wf.smelt.stations.some((s) => s.key === 'station:Furnace@99,0')
    && cb.pending === 6 && cb.out === 1 && cb.outNow === 1 && cb.usableNow === 0 && cb.usablePending === 4 && cb.usableKnown === true && cb.secs === 19 && cb.unknownCount === 1
    && wf.cook.hasOutput === true
    && wf.cook.ingredientsKnown === true
    && JSON.stringify(wf.cook.bag) === '[["HeartBerry",4]]'
    && JSON.stringify(wf.cook.chest) === '[["BombPepper",12],["Mushroom",20]]'
    && wf.cook.chestBase === 'base'
    && wf.food.hunger === 68
    && wf.farm.hasWork === true
    && wf.experience.recent.length === 2
    && wf.experience.recent[0].i === 1 && wf.experience.recent[0].kind === 'maintain' && wf.experience.recent[0].item === 'CopperMiningPick' && !wf.experience.recent[0].done
    && wf.experience.recent[1].i === 2 && wf.experience.recent[1].kind === 'smelt' && wf.experience.recent[1].item === 'CopperBar' && wf.experience.recent[1].agoS === 0 && wf.experience.recent[1].done,
    'SF6 AIReportWorld.BridgeJson round-trips smelt stations + usable (including 7th observed, excluding FromLoadOnly), cook, food, farm.has_work, and experience.recent',
    JSON.stringify(wf));

  // ---- 6. Null contracts across all 6 producers
  const gNull = readGoalFacts(nul.goal);
  const evNull = readEventsFacts(nul.events);
  const grNull = readGearFacts(nul.gear);
  const vtNull = readVitalsFacts(nul.vitals);
  const wfNull = readWorldFacts(nul.world);
  ok(nul.goal?.v === 0 && !gNull.known && gNull.warning.length > 0
    && nul.events?.v === 0 && !evNull.known && evNull.warning.length > 0
    && nul.gear?.v === 0 && !grNull.known && grNull.warning.length > 0
    && nul.vitals?.v === 0 && !vtNull.known && vtNull.warning.length > 0
    && nul.world?.v === 0 && !wfNull.known && wfNull.warning.length > 0,
    'SF7 null inputs for goal/events/gear/vitals/world emit {"v":0} and parse as known:false with non-empty warnings');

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
      wake: { trigger: 'periodic' },
      timeline: [],
      state: {
        work: { goal_now: { text: 'Wood 5개 모으기', by: 'me', count: 5 } },
        body: {
          me: { hp: '100/100', hunger: 80, hand: 'CopperMiningPick', tile: '-40,14', bag: { Wood: 2, CopperMiningPick: 2, WoodMiningPick: 1 }, gear: '' },
          inventory_actions: {
            bag_slots: [
              { slot: 0, item: 'CopperMiningPick', variation: 0, state: '새것(내구도 400/400)', count: 1 },
              { slot: 5, item: 'WoodMiningPick', variation: 0, state: '부서짐(내구도 0/최대 200)', count: 1 },
              { slot: 14, item: 'CopperMiningPick', variation: 0, state: '닳음(내구도 60/400, 15%)', count: 1 },
            ],
          },
        },
        world: {
          places: ['base 기지 (-32,32), 20칸', 'station:SalvageAndRepairStation@-40,15 본 제작대, 1칸'],
          chests: ['InventoryChest (-32,30) 18칸: 1분 전에 열었을 때 빈 칸 2/18, 든 것 ScrapPart 11'],
        },
      },
      recent: {},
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

  // ---- 8. C# -> JS 4-path codeQueries/fallbackQueries round-trip (stopped/held/plan_now/recent_first + trim/case)
  {
    const r20 = edge.r20_paths;
    const eq = (a, b) => JSON.stringify(a) === JSON.stringify(b);
    const replan = { wake: { trigger: 'action_replan' }, timeline: [], state: { work: {}, body: {}, world: {} }, recent: {} };
    const cqStopped = codeQueries(replan, { goalFacts: r20.stopped_padded });
    const fqStopped = fallbackQueries(replan, { goalFacts: r20.stopped_padded });
    const cqHeld = codeQueries(replan, { goalFacts: r20.held_lower });
    const fqHeld = fallbackQueries(replan, { goalFacts: r20.held_lower });
    const cqActive = codeQueries(replan, { goalFacts: r20.active_padded });
    const fqActive = fallbackQueries(replan, { goalFacts: r20.active_padded });
    const cqRecent = codeQueries(replan, { goalFacts: r20.recent_only });
    const fqRecent = fallbackQueries(replan, { goalFacts: r20.recent_only });
    ok(r20.stopped_padded?.stopped?.at_item === ' Wood '
      && eq(cqStopped, [{ q: 'goal', key: 'g:gather:Wood' }, { q: 'game', op: 'how', target: 'Wood' }])
      && eq(fqStopped, [{ q: 'goal', key: 'g:gather:Wood' }])
      && r20.held_lower?.stopped?.at_item === 'wood'
      && eq(cqHeld, [{ q: 'goal', key: 'g:gather' }])
      && eq(fqHeld, [{ q: 'goal', key: 'g:gather' }])
      && r20.active_padded?.plan_now?.item === ' Wood '
      && eq(cqActive, [{ q: 'goal', key: 'g:gather:Wood' }, { q: 'game', op: 'how', target: 'Wood' }])
      && eq(fqActive, [{ q: 'goal', key: 'g:gather:Wood' }])
      && r20.recent_only?.recent_first?.do === 'craft' && r20.recent_only?.recent_first?.item === 'CopperHelm'
      && eq(cqRecent, [{ q: 'goal', key: 'g:craft:CopperHelm' }, { q: 'game', op: 'how', target: 'CopperHelm' }])
      && eq(fqRecent, [{ q: 'goal', key: 'g:craft:CopperHelm' }]),
      'SF10 C#->JS R20 4-path round-trip (stopped/held/plan_now/recent_first) trims padded item and drops lowercase item in codeQueries/fallbackQueries',
      JSON.stringify({ cqStopped, fqStopped, cqHeld, fqHeld, cqActive, fqActive, cqRecent, fqRecent }));
  }

  // ---- 9. C# -> JS obs_facts v1 round-trip (AIReportObs.BridgeJson <-> readObsFacts)
  {
    const obsOk = readObsFacts(okc.obs);
    const obsEmpty = readObsFacts(edge.obs_empty);
    const obsNull = readObsFacts(nul.obs);
    ok(okc.obs?.v === OBS_FACTS_V && obsOk.known && obsOk.warning === ''
      && JSON.stringify(obsOk.suppressedCraftItems) === '["CopperBar","Wood"]'
      && edge.obs_empty?.v === OBS_FACTS_V && obsEmpty.known && obsEmpty.warning === '' && obsEmpty.suppressedCraftItems.length === 0
      && nul.obs?.v === 0 && !obsNull.known && obsNull.warning.length > 0 && obsNull.suppressedCraftItems.length === 0,
      'SF11 AIReportObs.BridgeJson v1 round-trips suppressed_craft_items (ok, empty, and null v0 contract)',
      JSON.stringify({ ok: okc.obs, empty: edge.obs_empty, nul: nul.obs, obsOk, obsEmpty, obsNull }));
  }
}

console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
